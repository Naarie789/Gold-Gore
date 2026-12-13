using System.Collections.Generic;
using GoldAndGore.Allies;
using GoldAndGore.Player;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

namespace GoldAndGore.Enemies
{
    /// <summary>
    /// Builds or validates a runtime <see cref="NavMeshSurface"/> over the arena's physics colliders
    /// using customized <see cref="NavMeshBuildSettings"/> (high step climb, slope angle, and compact agent radius)
    /// so cobble stairs, road islands, porches, bridges, and narrow village paths in Slavica Free 2022 Version
    /// connect into one continuous walkable NavMesh.
    /// </summary>
    public static class ArenaNavMeshBuilder
    {
        private static readonly Vector3 DefaultBakeVolumeSize = new Vector3(140f, 60f, 140f);

        public static NavMeshSurface EnsureArenaNavMeshBuilt(Vector3 arenaCenter, bool forceRebuild = false)
        {
            if (!forceRebuild && HasNavMeshNear(arenaCenter, 4f))
            {
                return Object.FindAnyObjectByType<NavMeshSurface>();
            }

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
            surface.overrideVoxelSize = true;
            surface.voxelSize = 0.10f;

            // Collect physics collider sources in the arena volume, excluding live Player/Enemy character colliders
            var sources = new List<NavMeshBuildSource>();
            var markups = new List<NavMeshBuildMarkup>();

            PlayerActor[] players = Object.FindObjectsByType<PlayerActor>();
            for (int i = 0; i < players.Length; i++)
            {
                if (players[i] != null)
                {
                    markups.Add(new NavMeshBuildMarkup
                    {
                        root = players[i].transform,
                        overrideArea = false,
                        ignoreFromBuild = true
                    });
                }
            }

            EnemyActor[] enemies = Object.FindObjectsByType<EnemyActor>();
            for (int i = 0; i < enemies.Length; i++)
            {
                if (enemies[i] != null)
                {
                    markups.Add(new NavMeshBuildMarkup
                    {
                        root = enemies[i].transform,
                        overrideArea = false,
                        ignoreFromBuild = true
                    });
                }
            }

            AllyActor[] allies = Object.FindObjectsByType<AllyActor>();
            for (int i = 0; i < allies.Length; i++)
            {
                if (allies[i] != null)
                {
                    markups.Add(new NavMeshBuildMarkup
                    {
                        root = allies[i].transform,
                        overrideArea = false,
                        ignoreFromBuild = true
                    });
                }
            }

            Bounds localBounds = new Bounds(arenaCenter, DefaultBakeVolumeSize);
            NavMeshBuilder.CollectSources(
                localBounds,
                surface.layerMask,
                NavMeshCollectGeometry.PhysicsColliders,
                surface.defaultArea,
                markups,
                sources);

            if (sources.Count == 0)
            {
                surface.BuildNavMesh();
                return surface;
            }

            // Tune build settings so 0.46m cobble stairs, road islands, and narrow village paths connect seamlessly
            NavMeshBuildSettings buildSettings = surface.GetBuildSettings();
            buildSettings.agentRadius = 0.28f;
            buildSettings.agentHeight = 1.8f;
            buildSettings.agentClimb = 0.85f;
            buildSettings.agentSlope = 58f;
            buildSettings.overrideVoxelSize = true;
            buildSettings.voxelSize = 0.10f;
            buildSettings.minRegionArea = 0.5f;

            surface.RemoveData();
            NavMeshData data = NavMeshBuilder.BuildNavMeshData(
                buildSettings,
                sources,
                localBounds,
                surface.transform.position,
                surface.transform.rotation);

            if (data != null)
            {
                surface.navMeshData = data;
                surface.AddData();
            }
            else
            {
                surface.BuildNavMesh();
            }

            return surface;
        }

        public static bool HasNavMeshNear(Vector3 position, float maxDistance = 5f)
        {
            return NavMesh.SamplePosition(position, out _, Mathf.Max(0.5f, maxDistance), NavMesh.AllAreas);
        }
    }
}
