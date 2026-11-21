using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace GoldAndGore.Enemies
{
    /// <summary>
    /// Builds or validates a runtime <see cref="NavMeshSurface"/> over the arena's physics colliders
    /// (terrain, buildings, fences, rocks, and props) so <see cref="NavMeshAgent"/> enemies can pathfind intelligently.
    /// </summary>
    public static class ArenaNavMeshBuilder
    {
        private static readonly Vector3 DefaultBakeVolumeSize = new Vector3(110f, 50f, 110f);

        /// <summary>
        /// Ensures a playable NavMesh exists around <paramref name="arenaCenter"/>.
        /// Uses <see cref="NavMeshCollectGeometry.PhysicsColliders"/> within a volume around the arena
        /// so third-party environment meshes (such as Slavica Free 2022 Version) bake cleanly without requiring Read/Write mesh flags.
        /// </summary>
        public static NavMeshSurface EnsureArenaNavMeshBuilt(Vector3 arenaCenter, bool forceRebuild = false)
        {
            if (!forceRebuild && HasNavMeshNear(arenaCenter, 4f))
            {
                return Object.FindAnyObjectByType<NavMeshSurface>();
            }

            // Ensure there is at least one collider in the scene before attempting a physics-collider NavMesh bake
            Collider anyCollider = Object.FindAnyObjectByType<Collider>();
            if (anyCollider == null)
            {
                return null;
            }

            NavMeshSurface surface = Object.FindAnyObjectByType<NavMeshSurface>();
            if (surface == null)
            {
                GameObject surfaceGo = GameObject.Find("Arena_NavMeshSurface");
                if (surfaceGo == null)
                {
                    surfaceGo = new GameObject("Arena_NavMeshSurface");
                }

                surface = surfaceGo.GetComponent<NavMeshSurface>();
                if (surface == null)
                {
                    surface = surfaceGo.AddComponent<NavMeshSurface>();
                }
            }

            surface.transform.position = Vector3.zero;
            surface.transform.rotation = Quaternion.identity;
            surface.collectObjects = CollectObjects.Volume;
            surface.center = arenaCenter;
            surface.size = DefaultBakeVolumeSize;
            surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
            surface.agentTypeID = 0;

            surface.BuildNavMesh();
            return surface;
        }

        public static bool HasNavMeshNear(Vector3 position, float maxDistance = 5f)
        {
            return NavMesh.SamplePosition(position, out _, Mathf.Max(0.5f, maxDistance), NavMesh.AllAreas);
        }
    }
}
