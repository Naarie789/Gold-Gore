using System.Collections.Generic;
using GoldAndGore.Presentation;
using GoldAndGore.Stats;
using UnityEngine;
using UnityEngine.AI;

namespace GoldAndGore.Enemies
{
    /// <summary>
    /// Object pool for <see cref="EnemyActor"/> instances keyed by <see cref="EnemyDefinition.ArchetypeId"/>.
    /// Equips pooled enemies with a <see cref="NavMeshAgent"/> for intelligent pathfinding around obstacles,
    /// a <see cref="CapsuleCollider"/> for melee hit detection, and a <see cref="CharacterAnimatorBridge"/>
    /// for upright skeletal walk/attack animations.
    /// </summary>
    public sealed class EnemyPool
    {
        private readonly Transform _poolContainer;
        private readonly Dictionary<string, Stack<EnemyActor>> _inactiveByArchetype = new Dictionary<string, Stack<EnemyActor>>();
        private readonly HashSet<EnemyActor> _allPooledInstances = new HashSet<EnemyActor>();
        private readonly Dictionary<Texture2D, Material> _texturedMaterialsCache = new Dictionary<Texture2D, Material>();

        public int TotalInactiveCount
        {
            get
            {
                int total = 0;
                foreach (KeyValuePair<string, Stack<EnemyActor>> pair in _inactiveByArchetype)
                {
                    total += pair.Value.Count;
                }

                return total;
            }
        }

        public EnemyPool(Transform poolContainer = null)
        {
            _poolContainer = poolContainer;
        }

        public EnemyActor Acquire(EnemyDefinition definition, Vector3 position, Quaternion rotation)
        {
            Quaternion uprightRotation = Quaternion.Euler(0f, rotation.eulerAngles.y, 0f);
            string key = GetKey(definition);

            if (_inactiveByArchetype.TryGetValue(key, out Stack<EnemyActor> stack))
            {
                while (stack.Count > 0)
                {
                    EnemyActor pooled = stack.Pop();
                    if (pooled != null)
                    {
                        _allPooledInstances.Remove(pooled);

                        NavMeshAgent agent = pooled.GetComponent<NavMeshAgent>();
                        if (agent != null && agent.enabled)
                        {
                            agent.enabled = false;
                        }

                        pooled.transform.SetPositionAndRotation(position, uprightRotation);
                        pooled.transform.localScale = Vector3.one;
                        pooled.gameObject.SetActive(true);
                        return pooled;
                    }
                }
            }

            return CreateNewInstance(definition, position, uprightRotation);
        }

        public void Release(EnemyActor enemy)
        {
            if (enemy == null || _allPooledInstances.Contains(enemy))
            {
                return;
            }

            string key = GetKey(enemy.Definition);
            if (!_inactiveByArchetype.TryGetValue(key, out Stack<EnemyActor> stack))
            {
                stack = new Stack<EnemyActor>();
                _inactiveByArchetype[key] = stack;
            }

            NavMeshAgent agent = enemy.GetComponent<NavMeshAgent>();
            if (agent != null && agent.enabled)
            {
                agent.enabled = false;
            }

            _allPooledInstances.Add(enemy);
            enemy.gameObject.SetActive(false);

            if (_poolContainer != null)
            {
                enemy.transform.SetParent(_poolContainer, worldPositionStays: false);
            }

            stack.Push(enemy);
        }

        public void ClearAndDestroyAll()
        {
            foreach (KeyValuePair<string, Stack<EnemyActor>> pair in _inactiveByArchetype)
            {
                Stack<EnemyActor> stack = pair.Value;
                while (stack.Count > 0)
                {
                    EnemyActor actor = stack.Pop();
                    if (actor != null)
                    {
                        if (Application.isPlaying)
                        {
                            Object.Destroy(actor.gameObject);
                        }
                        else
                        {
                            Object.DestroyImmediate(actor.gameObject);
                        }
                    }
                }
            }

            _inactiveByArchetype.Clear();
            _allPooledInstances.Clear();

            foreach (KeyValuePair<Texture2D, Material> pair in _texturedMaterialsCache)
            {
                if (pair.Value != null)
                {
                    if (Application.isPlaying)
                    {
                        Object.Destroy(pair.Value);
                    }
                    else
                    {
                        Object.DestroyImmediate(pair.Value);
                    }
                }
            }
            _texturedMaterialsCache.Clear();
        }

        private EnemyActor CreateNewInstance(EnemyDefinition definition, Vector3 position, Quaternion uprightRotation)
        {
            string displayName = definition != null ? definition.DisplayName : "Enemy";
            var rootGo = new GameObject($"Enemy_{displayName}");
            if (_poolContainer != null)
            {
                rootGo.transform.SetParent(_poolContainer, worldPositionStays: false);
            }

            rootGo.transform.SetPositionAndRotation(position, uprightRotation);
            rootGo.transform.localScale = Vector3.one;

            Transform visualTransform = null;
            if (definition != null && definition.VisualPrefab != null)
            {
                GameObject visual = Object.Instantiate(definition.VisualPrefab, rootGo.transform);
                visual.name = "VisualModel";
                visual.transform.localPosition = Vector3.zero;
                visual.transform.localRotation = Quaternion.identity;
                visual.transform.localScale = Vector3.one;
                visualTransform = visual.transform;

                if (definition.VisualTexture != null)
                {
                    Material texturedMat = GetOrCreateTexturedMaterial(definition.VisualTexture);
                    if (texturedMat != null)
                    {
                        Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(includeInactive: true);
                        for (int i = 0; i < renderers.Length; i++)
                        {
                            if (renderers[i] != null)
                            {
                                renderers[i].sharedMaterial = texturedMat;
                            }
                        }
                    }
                }
            }

            if (rootGo.GetComponent<Collider>() == null)
            {
                var capsule = rootGo.AddComponent<CapsuleCollider>();
                capsule.height = 1.8f;
                capsule.radius = 0.38f;
                capsule.center = new Vector3(0f, 0.9f, 0f);
            }

            NavMeshAgent agent = rootGo.GetComponent<NavMeshAgent>();
            if (agent == null)
            {
                agent = rootGo.AddComponent<NavMeshAgent>();
                agent.radius = 0.36f;
                agent.height = 1.8f;
                agent.baseOffset = 0f;
                agent.acceleration = 28f;
                agent.angularSpeed = 540f;
                agent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;
                agent.avoidancePriority = Random.Range(30, 70);
                agent.autoBraking = false;
                agent.updateRotation = false;
                agent.enabled = false; // Enabled in EnemyActor.InitializeForSpawn once warped onto NavMesh
            }

            HealthComponent health = rootGo.GetComponent<HealthComponent>();
            if (health == null)
            {
                health = rootGo.AddComponent<HealthComponent>();
            }

            EnemyActor actor = rootGo.AddComponent<EnemyActor>();

            CharacterAnimatorBridge animBridge = rootGo.GetComponent<CharacterAnimatorBridge>();
            if (animBridge == null)
            {
                animBridge = rootGo.AddComponent<CharacterAnimatorBridge>();
            }

            animBridge.Initialize(
                health: health,
                enemyActor: actor,
                proceduralVisualTarget: visualTransform);

            return actor;
        }

        private Material GetOrCreateTexturedMaterial(Texture2D texture)
        {
            if (texture == null)
            {
                return null;
            }

            if (_texturedMaterialsCache.TryGetValue(texture, out Material cached) && cached != null)
            {
                return cached;
            }

            Shader litShader = Shader.Find("Universal Render Pipeline/Lit")
                               ?? Shader.Find("Universal Render Pipeline/Simple Lit")
                               ?? Shader.Find("Standard");

            if (litShader == null)
            {
                return null;
            }

            var mat = new Material(litShader)
            {
                name = $"EnemyPalette_{texture.name}",
                mainTexture = texture,
                color = Color.white
            };

            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", texture);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", texture);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.12f);

            _texturedMaterialsCache[texture] = mat;
            return mat;
        }

        private static string GetKey(EnemyDefinition definition)
        {
            if (definition == null || string.IsNullOrEmpty(definition.ArchetypeId))
            {
                return "default_enemy";
            }

            return definition.ArchetypeId;
        }
    }
}
