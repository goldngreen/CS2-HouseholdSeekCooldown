using System.Text;
using Colossal.Logging;
using Game;
using Game.Agents;
using Game.Buildings;
using Game.Citizens;
using Game.Common;
using Game.Pathfind;
using Game.Prefabs;
using Game.Simulation;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;

namespace HouseholdSeekCooldown
{
    /// <summary>
    /// v3: v2 behaviour plus diagnostics.
    ///
    /// Behaviour (unchanged from v2): a household with a valid home that completed a search and is
    /// still seeking (the silent-failure path in HouseholdFindPropertySystem) has PropertySeeker
    /// switched off.
    ///
    /// Diagnostics, logged about every 4096 simulation frames:
    ///  - home searches started, split by the kind of household that started them
    ///  - snapshot of households currently seeking, by kind
    ///  - households this mod stopped that came back onto the search list, and how fast
    ///  - a few sample buildings for households whose home is not a valid home in the game data
    /// </summary>
    public partial class HouseholdSeekCooldownSystem : GameSystemBase
    {
        private const uint kLogEveryFrames = 4096;
        private const int kSamplesPerLog = 5;

        private enum Kind
        {
            ValidHome = 0,         // PropertyRenter -> existing building with a Renter buffer
            HomeNoRenterBuffer,    // PropertyRenter -> entity exists but has no Renter buffer
            HomeMissing,           // PropertyRenter -> entity no longer exists
            NoHome,                // no PropertyRenter, or m_Property is null (newcomers etc.)
            Homeless,              // HomelessHousehold
            MovingAway,
            TouristOrCommuter,
            Count
        }

        private static readonly string[] s_KindNames =
        {
            "validHome", "homeNoRenterBuf", "homeMissing", "noHome", "homeless", "movingAway", "touristOrCommuter"
        };

        private static readonly ILog s_Log = LogManager.GetLogger(nameof(HouseholdSeekCooldown)).SetShowsErrorsInUI(false);

        private SimulationSystem m_SimulationSystem;
        private PrefabSystem m_PrefabSystem;
        private EntityQuery m_AllSeekersQuery;

        // last m_LastPropertySeekFrame seen for every enabled seeker (to detect search starts)
        private NativeParallelHashMap<Entity, uint> m_LastSeek;
        // v2: m_LastPropertySeekFrame recorded when a valid-home household was seen idle
        private NativeParallelHashMap<Entity, uint> m_IdleSeen;
        // households this mod stopped -> frame stopped
        private NativeParallelHashMap<Entity, uint> m_Stopped;

        private readonly int[] m_Starts = new int[(int)Kind.Count];
        private readonly int[] m_Snapshot = new int[(int)Kind.Count];
        private int m_StoppedSinceLog;
        private int m_ReEnabledSinceLog;
        private long m_ReEnableDelaySum;
        private uint m_ReEnableDelayMin = uint.MaxValue;
        private int m_Passes;
        private uint m_LastLogFrame;
        private readonly StringBuilder m_Samples = new StringBuilder();
        private int m_SampleCount;

        public override int GetUpdateInterval(SystemUpdatePhase phase) => 16;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_SimulationSystem = World.GetOrCreateSystemManaged<SimulationSystem>();
            m_PrefabSystem = World.GetOrCreateSystemManaged<PrefabSystem>();
            m_LastSeek = new NativeParallelHashMap<Entity, uint>(65536, Allocator.Persistent);
            m_IdleSeen = new NativeParallelHashMap<Entity, uint>(65536, Allocator.Persistent);
            m_Stopped = new NativeParallelHashMap<Entity, uint>(65536, Allocator.Persistent);
            m_AllSeekersQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[]
                {
                    ComponentType.ReadOnly<Household>(),
                    ComponentType.ReadWrite<PropertySeeker>(),   // enableable: only enabled ones match
                    ComponentType.ReadOnly<HouseholdCitizen>(),
                },
                None = new[]
                {
                    ComponentType.ReadOnly<Deleted>(),
                    ComponentType.ReadOnly<Temp>(),
                },
            });
            Setting.DiagnosticsChanged += OnDiagnosticsChanged;
            s_Log.Info("HouseholdSeekCooldownSystem v4 created (v3 behaviour; diagnostics switchable in Options)");
        }

        private volatile bool m_DiagnosticsToggled;

        private void OnDiagnosticsChanged(bool enabled)
        {
            m_DiagnosticsToggled = true;
        }

        private static bool DiagnosticsEnabled => Mod.Settings != null && Mod.Settings.EnableDiagnostics;

        protected override void OnDestroy()
        {
            Setting.DiagnosticsChanged -= OnDiagnosticsChanged;
            if (m_LastSeek.IsCreated) m_LastSeek.Dispose();
            if (m_IdleSeen.IsCreated) m_IdleSeen.Dispose();
            if (m_Stopped.IsCreated) m_Stopped.Dispose();
            base.OnDestroy();
        }

        private Kind Classify(Entity e, out Entity home)
        {
            home = Entity.Null;
            if (EntityManager.HasComponent<TouristHousehold>(e) || EntityManager.HasComponent<CommuterHousehold>(e)) return Kind.TouristOrCommuter;
            if (EntityManager.HasComponent<MovingAway>(e)) return Kind.MovingAway;
            if (EntityManager.HasComponent<HomelessHousehold>(e)) return Kind.Homeless;
            if (!EntityManager.HasComponent<PropertyRenter>(e)) return Kind.NoHome;
            home = EntityManager.GetComponentData<PropertyRenter>(e).m_Property;
            if (home == Entity.Null) return Kind.NoHome;
            if (!EntityManager.Exists(home)) return Kind.HomeMissing;
            if (!EntityManager.HasBuffer<Renter>(home)) return Kind.HomeNoRenterBuffer;
            return Kind.ValidHome;
        }

        private void AddSample(Kind kind, Entity household, Entity home)
        {
            if (m_SampleCount >= kSamplesPerLog) return;
            m_SampleCount++;
            string prefabName = "?";
            string pos = "?";
            if (home != Entity.Null && EntityManager.Exists(home))
            {
                if (EntityManager.HasComponent<PrefabRef>(home) &&
                    m_PrefabSystem.TryGetPrefab(EntityManager.GetComponentData<PrefabRef>(home), out PrefabBase prefab))
                {
                    prefabName = prefab.name;
                }
                if (EntityManager.HasComponent<Game.Objects.Transform>(home))
                {
                    var p = EntityManager.GetComponentData<Game.Objects.Transform>(home).m_Position;
                    pos = $"({p.x:F0}, {p.z:F0})";
                }
            }
            m_Samples.Append($"\n    {s_KindNames[(int)kind]}: household {household.Index}, home entity {home.Index}:{home.Version}, prefab '{prefabName}', position {pos}");
        }

        protected override void OnUpdate()
        {
            uint frame = m_SimulationSystem.frameIndex;
            bool diag = DiagnosticsEnabled;

            if (m_DiagnosticsToggled)
            {
                m_DiagnosticsToggled = false;
                m_Stopped.Clear();
                ResetCounters();
                m_LastLogFrame = frame;
                s_Log.Info($"Diagnostics switched {(diag ? "ON" : "off")}");
            }

            // New game loaded: forget everything.
            if (frame < m_LastLogFrame || frame - m_LastLogFrame > 262144)
            {
                m_LastSeek.Clear();
                m_IdleSeen.Clear();
                m_Stopped.Clear();
                ResetCounters();
                m_LastLogFrame = frame;
            }

            for (int k = 0; k < m_Snapshot.Length; k++) m_Snapshot[k] = 0;

            if (!m_AllSeekersQuery.IsEmptyIgnoreFilter)
            {
                using (NativeArray<Entity> entities = m_AllSeekersQuery.ToEntityArray(Allocator.Temp))
                {
                    for (int i = 0; i < entities.Length; i++)
                    {
                        Entity e = entities[i];
                        Kind kind = Classify(e, out Entity home);
                        if (diag) m_Snapshot[(int)kind]++;

                        uint last = EntityManager.GetComponentData<PropertySeeker>(e).m_LastPropertySeekFrame;

                        // Came back onto the list after this mod stopped it?
                        if (diag && m_Stopped.TryGetValue(e, out uint stoppedAt))
                        {
                            m_ReEnabledSinceLog++;
                            uint delay = frame - stoppedAt;
                            m_ReEnableDelaySum += delay;
                            if (delay < m_ReEnableDelayMin) m_ReEnableDelayMin = delay;
                            m_Stopped.Remove(e);
                        }

                        // Search start detection (m_LastPropertySeekFrame changed since last seen).
                        bool known = m_LastSeek.TryGetValue(e, out uint prev);
                        bool startedNow = known
                            ? (last != prev && last != 0)
                            : (last != 0 && last <= frame && frame - last <= 16); // first sighting, started this pass
                        {
                            if (diag && startedNow)
                            {
                                m_Starts[(int)kind]++;
                                if (kind == Kind.HomeNoRenterBuffer || kind == Kind.HomeMissing)
                                {
                                    AddSample(kind, e, home);
                                }
                            }
                        }
                        m_LastSeek[e] = last;

                        // v2 behaviour, valid homes only, idle only.
                        if (kind != Kind.ValidHome || EntityManager.HasBuffer<PathInformations>(e))
                        {
                            continue;
                        }
                        if (m_IdleSeen.TryGetValue(e, out uint seen) && last != seen && last != 0 && last <= frame)
                        {
                            EntityManager.SetComponentEnabled<PropertySeeker>(e, false);
                            m_IdleSeen.Remove(e);
                            m_LastSeek.Remove(e);
                            if (diag) m_Stopped[e] = frame;
                            m_StoppedSinceLog++;
                        }
                        else
                        {
                            m_IdleSeen[e] = last;
                        }
                    }
                }
            }

            if (m_LastSeek.Count() > 120000) m_LastSeek.Clear();
            if (m_IdleSeen.Count() > 120000) m_IdleSeen.Clear();
            if (m_Stopped.Count() > 120000) m_Stopped.Clear();

            m_Passes++;
            if (!diag && frame - m_LastLogFrame >= kLogEveryFrames)
            {
                // Keep the timer moving so the "new game loaded" check above never fires by accident.
                m_LastLogFrame = frame;
                m_Passes = 0;
            }
            if (diag && frame - m_LastLogFrame >= kLogEveryFrames)
            {
                var sb = new StringBuilder();
                sb.Append($"frame {frame}, passes {m_Passes}");
                sb.Append("\n  search starts by kind:");
                int total = 0;
                for (int k = 0; k < m_Starts.Length; k++) total += m_Starts[k];
                for (int k = 0; k < m_Starts.Length; k++) sb.Append($" {s_KindNames[k]}={m_Starts[k]}");
                sb.Append($" (total {total})");
                sb.Append("\n  seeking now by kind:");
                for (int k = 0; k < m_Snapshot.Length; k++) sb.Append($" {s_KindNames[k]}={m_Snapshot[k]}");
                sb.Append($"\n  stopped by mod {m_StoppedSinceLog}; came back on list {m_ReEnabledSinceLog}");
                if (m_ReEnabledSinceLog > 0)
                {
                    sb.Append($" (avg {m_ReEnableDelaySum / m_ReEnabledSinceLog} frames, min {m_ReEnableDelayMin} frames after stop)");
                }
                if (m_SampleCount > 0)
                {
                    sb.Append("\n  sample households with an invalid home:");
                    sb.Append(m_Samples.ToString());
                }
                s_Log.Info(sb.ToString());
                ResetCounters();
                m_LastLogFrame = frame;
            }
        }

        private void ResetCounters()
        {
            for (int k = 0; k < m_Starts.Length; k++) m_Starts[k] = 0;
            m_StoppedSinceLog = 0;
            m_ReEnabledSinceLog = 0;
            m_ReEnableDelaySum = 0;
            m_ReEnableDelayMin = uint.MaxValue;
            m_Passes = 0;
            m_Samples.Clear();
            m_SampleCount = 0;
        }
    }
}
