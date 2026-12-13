using System.Collections.Generic;
using GoldAndGore.Allies;
using GoldAndGore.Combat;
using GoldAndGore.Core;
using GoldAndGore.Enemies;
using GoldAndGore.Gambling;
using GoldAndGore.Player;
using GoldAndGore.Presentation;
using GoldAndGore.Stats;
using GoldAndGore.Waves;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GoldAndGore.Editor
{
    /// <summary>
    /// One-click Editor utility that generates the default ScriptableObject data assets
    /// (linked to Rio, LongSword.001, and Free Medieval 3D People Low Poly Pack)
    /// and wires the active Arena scene (such as Slavica Free 2022 Version) for immediate playtesting.
    /// </summary>
    public static class GoldAndGoreSceneSetupEditor
    {
        private const string DataFolder = "Assets/_Project/Data";
        private const string Slavica2022ScenePath = "Assets/EmaceArt/Slavic World Free/Scene/Slavica Free 2022 Version.unity";
        private const string MainMenuScenePath = "Assets/Scenes/MainMenu.unity";

        [MenuItem("Gold & Gore/Open & Setup Slavica Free 2022 Arena")]
        public static void OpenAndSetupSlavica2022Arena()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                EditorSceneManager.OpenScene(Slavica2022ScenePath, OpenSceneMode.Single);
                SetupArenaSceneAndAssets();
            }
        }

        [MenuItem("Gold & Gore/Create & Register MainMenu Scene (Multi-Scene)")]
        public static void CreateAndRegisterMainMenuScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            EnsureFolderExists("Assets/Scenes");
            UnityEngine.SceneManagement.Scene menuScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera");
            Camera cam = camGo.AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.08f, 0.04f, 0.04f, 1f);
            camGo.AddComponent<AudioListener>();

            var controllerGo = new GameObject("MainMenuSceneController");
            MainMenuSceneController controller = controllerGo.AddComponent<MainMenuSceneController>();
            InputActionAsset inputAsset = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/InputSystem_Actions.inputactions");
            AssignPrivateReference(controller, "_inputActionsAsset", inputAsset);

            EditorSceneManager.SaveScene(menuScene, MainMenuScenePath);

            var buildScenes = new List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(MainMenuScenePath, true),
                new EditorBuildSettingsScene(Slavica2022ScenePath, true)
            };

            EditorBuildSettingsScene[] existing = EditorBuildSettings.scenes;
            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i].path != MainMenuScenePath && existing[i].path != Slavica2022ScenePath)
                {
                    buildScenes.Add(existing[i]);
                }
            }

            EditorBuildSettings.scenes = buildScenes.ToArray();
            Debug.Log("[Gold & Gore] Created Assets/Scenes/MainMenu.unity and registered Multi-Scene Build Settings (MainMenu -> Slavica Free 2022 Version).");
        }

        [MenuItem("Gold & Gore/Setup Arena Scene & Default Data Assets")]
        public static void SetupArenaSceneAndAssets()
        {
            EnsureFolderExists("Assets/_Project");
            EnsureFolderExists(DataFolder);

            // 1. Create or load default ScriptableObject assets
            EntityStatsDefinition playerStats = CreateOrLoadAsset<EntityStatsDefinition>(
                $"{DataFolder}/PlayerStatsDefinition.asset",
                () => EntityStatsDefinition.CreateRuntimeDefault(allowBelowBase: true));

            EnsureStartingHealthRegenOnPlayerStats(playerStats, 1.5f);

            GameObject longswordPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/VertexModeler/LowpolyMedievalWeaponPack/Prefab/LongSword.001.prefab");

            WeaponDefinition longswordWeapon = CreateOrLoadAsset<WeaponDefinition>(
                $"{DataFolder}/LongswordWeapon.asset",
                () => WeaponDefinition.CreateRuntimeDefault("Knight's Longsword", bonusBaseDamage: 15f));

            AssignPrivateReference(longswordWeapon, "_visualPrefab", longswordPrefab);

            EnsureFolderExists($"{DataFolder}/Weapons");
            WeaponDropConfig weaponDropConfig = CreateOrUpdateWeaponArsenalAndDropConfig();

            GamblingConfig gamblingConfig = CreateOrLoadAsset<GamblingConfig>(
                $"{DataFolder}/GamblingConfig.asset",
                () => GamblingConfig.CreateRuntimeDefault(requireIntermissionState: true));

            EnemyDefinition peasantDef = CreateOrUpdateEnemyAsset(
                $"{DataFolder}/Enemy_Peasant.asset",
                "peasant_basic",
                "Mad Peasant",
                EnemyArchetypeCategory.Basic,
                "Assets/Free Medieval 3D People Low Poly Pack/fbx/people_unity/peasant_1.fbx",
                baseHealth: 40f,
                baseDamage: 8f,
                baseArmor: 5f,
                baseMoveSpeed: 4.2f,
                baseGold: 12);

            EnemyDefinition fastCitizenDef = CreateOrUpdateEnemyAsset(
                $"{DataFolder}/Enemy_CityDweller_Fast.asset",
                "city_dweller_fast",
                "Frenzied Townsman",
                EnemyArchetypeCategory.Fast,
                "Assets/Free Medieval 3D People Low Poly Pack/fbx/people_unity/city_dwellers_1.fbx",
                baseHealth: 30f,
                baseDamage: 7f,
                baseArmor: 2f,
                baseMoveSpeed: 5.8f,
                baseGold: 14);

            EnemyDefinition tankNobleDef = CreateOrUpdateEnemyAsset(
                $"{DataFolder}/Enemy_RichCitizen_Tank.asset",
                "rich_citizen_tank",
                "Gilded Brute",
                EnemyArchetypeCategory.Tank,
                "Assets/Free Medieval 3D People Low Poly Pack/fbx/people_unity/rich_citizzens_1.fbx",
                baseHealth: 85f,
                baseDamage: 13f,
                baseArmor: 22f,
                baseMoveSpeed: 3.2f,
                baseGold: 22);

            EnemyDefinition eliteQueenDef = CreateOrUpdateEnemyAsset(
                $"{DataFolder}/Enemy_Queen_Elite.asset",
                "queen_elite",
                "Crimson Queen",
                EnemyArchetypeCategory.Elite,
                "Assets/Free Medieval 3D People Low Poly Pack/fbx/people_unity/queen.fbx",
                baseHealth: 130f,
                baseDamage: 18f,
                baseArmor: 30f,
                baseMoveSpeed: 4.5f,
                baseGold: 40);

            EnemyDefinition bossKingDef = CreateOrUpdateEnemyAsset(
                $"{DataFolder}/Enemy_King_Boss.asset",
                "king_boss",
                "Usurper King",
                EnemyArchetypeCategory.Boss,
                "Assets/Free Medieval 3D People Low Poly Pack/fbx/people_unity/king.fbx",
                baseHealth: 260f,
                baseDamage: 26f,
                baseArmor: 45f,
                baseMoveSpeed: 4.0f,
                baseGold: 100);

            WaveProgressionConfig waveConfig = CreateOrLoadAsset<WaveProgressionConfig>(
                $"{DataFolder}/WaveProgressionConfig.asset",
                () => WaveProgressionConfig.CreateRuntimeDefault(peasantDef));

            var roster = new List<WaveArchetypeEntry>
            {
                new WaveArchetypeEntry(peasantDef, unlockWave: 1, selectionWeight: 20, isBoss: false),
                new WaveArchetypeEntry(fastCitizenDef, unlockWave: 4, selectionWeight: 14, isBoss: false),
                new WaveArchetypeEntry(tankNobleDef, unlockWave: 10, selectionWeight: 10, isBoss: false),
                new WaveArchetypeEntry(eliteQueenDef, unlockWave: 20, selectionWeight: 5, isBoss: false),
                new WaveArchetypeEntry(bossKingDef, unlockWave: 10, selectionWeight: 1, isBoss: true)
            };
            AssignPrivateList(waveConfig, "_archetypeRoster", roster);

            AssetDatabase.SaveAssets();

            // 2. Build or update Arena geometry, Rio player, gambling table prop, and bootstrapper in the active scene
            SetupSceneObjects(playerStats, longswordWeapon, gamblingConfig, waveConfig, peasantDef, weaponDropConfig);

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            Debug.Log("[Gold & Gore] Arena scene and default ScriptableObject assets configured in Assets/_Project/Data.");
        }

        private static void SetupSceneObjects(
            EntityStatsDefinition playerStats,
            WeaponDefinition startingWeapon,
            GamblingConfig gamblingConfig,
            WaveProgressionConfig waveConfig,
            EnemyDefinition fallbackEnemy,
            WeaponDropConfig weaponDropConfig)
        {
            bool hasExistingMapEnvironment = GameObject.Find("Terrain") != null || GameObject.Find("Environments") != null;
            GameObject floor = GameObject.Find("Arena_Floor");

            if (hasExistingMapEnvironment)
            {
                // Remove any artificial white plane in Slavica Free 2022 Version so the natural terrain is used
                if (floor != null)
                {
                    Object.DestroyImmediate(floor);
                }
            }
            else if (floor == null)
            {
                floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
                floor.name = "Arena_Floor";
                floor.transform.position = Vector3.zero;
                floor.transform.localScale = new Vector3(4f, 1f, 4f);
            }

            Vector3 playerBasePos = hasExistingMapEnvironment
                ? SnapPositionToGround(ArenaRunBootstrapper.DefaultVillageEntrancePosition, 0.05f)
                : SnapPositionToGround(new Vector3(0f, 0f, 0f), 0.05f);

            Vector3 courtyardFocalPos = hasExistingMapEnvironment
                ? SnapPositionToGround(ArenaRunBootstrapper.DefaultVillageCourtyardFocalPosition, 0f)
                : SnapPositionToGround(new Vector3(0f, 0f, 4.5f), 0f);

            // Gambling Table prop scaled to 0.4 placed indoors inside the Slavica Guild/Tavern Hall ground floor
            GameObject tableInstance = GameObject.Find("Arena_GamblingTableProp");
            if (tableInstance == null)
            {
                GameObject tableAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/gambling_table.glb");
                if (tableAsset != null)
                {
                    tableInstance = (GameObject)PrefabUtility.InstantiatePrefab(tableAsset);
                    tableInstance.name = "Arena_GamblingTableProp";
                }
            }

            if (tableInstance != null)
            {
                tableInstance.transform.localScale = new Vector3(0.4f, 0.4f, 0.4f);
                if (hasExistingMapEnvironment)
                {
                    Vector3 indoorAnchor = ArenaRunBootstrapper.ResolveIndoorGamblingTableAnchor();
                    tableInstance.transform.position = indoorAnchor;
                    tableInstance.transform.rotation = Quaternion.Euler(0f, -90f, 0f);
                    ArenaRunBootstrapper.SnapPropBottomFlushToIndoorFloor(tableInstance.transform, indoorAnchor);
                }
                else
                {
                    tableInstance.transform.position = SnapPositionToGround(new Vector3(0f, 0f, 4.5f), 0f);
                }

                GameObject diceInstance = GameObject.Find("Arena_GamblingDiceProp");
                if (diceInstance == null)
                {
                    GameObject diceAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/dice.glb");
                    if (diceAsset != null)
                    {
                        diceInstance = (GameObject)PrefabUtility.InstantiatePrefab(diceAsset);
                        diceInstance.name = "Arena_GamblingDiceProp";
                    }
                }

                if (diceInstance != null)
                {
                    diceInstance.transform.localScale = new Vector3(0.18f, 0.18f, 0.18f);
                    ArenaRunBootstrapper.PlaceDiceFlushOnTableTop(diceInstance.transform, tableInstance.transform);
                }
            }

            // 8 Spawn Points snapped to open village courtyard/lane ground positions
            GameObject spawnRoot = GameObject.Find("Arena_SpawnPoints");
            if (spawnRoot == null)
            {
                spawnRoot = new GameObject("Arena_SpawnPoints");
            }

            var spawnTransforms = new Transform[8];
            const float radius = 14f;
            for (int i = 0; i < 8; i++)
            {
                string ptName = $"SpawnPoint_{i + 1}";
                Transform existing = spawnRoot.transform.Find(ptName);
                if (existing == null)
                {
                    var ptGo = new GameObject(ptName);
                    ptGo.transform.SetParent(spawnRoot.transform, worldPositionStays: false);
                    existing = ptGo.transform;
                }

                Vector3 rawPos;
                if (hasExistingMapEnvironment && i < ArenaRunBootstrapper.DefaultVillageSpawnPointOffsets.Length)
                {
                    rawPos = ArenaRunBootstrapper.DefaultVillageSpawnPointOffsets[i];
                }
                else
                {
                    float angle = (i / 8f) * Mathf.PI * 2f;
                    rawPos = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                }

                Vector3 groundedPos = SnapPositionToGround(rawPos, 0.05f);
                existing.position = groundedPos;

                Vector3 lookToPlayer = playerBasePos - groundedPos;
                lookToPlayer.y = 0f;
                existing.rotation = lookToPlayer.sqrMagnitude > 0.01f
                    ? Quaternion.LookRotation(lookToPlayer.normalized, Vector3.up)
                    : Quaternion.identity;

                spawnTransforms[i] = existing;
            }

            // Player (Rio) in First-Person
            PlayerActor playerActor = Object.FindAnyObjectByType<PlayerActor>();
            if (playerActor == null)
            {
                GameObject rioPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/Unity Technologies/LowpolyCharacterRio/Prefabs/Rio.prefab");

                GameObject playerGo = rioPrefab != null
                    ? (GameObject)PrefabUtility.InstantiatePrefab(rioPrefab)
                    : new GameObject("Rio_Player");

                playerGo.name = "Rio_Player";
                playerActor = playerGo.GetComponent<PlayerActor>();
                if (playerActor == null)
                {
                    playerActor = playerGo.AddComponent<PlayerActor>();
                }

                if (playerGo.GetComponent<CharacterAnimatorBridge>() == null)
                {
                    playerGo.AddComponent<CharacterAnimatorBridge>();
                }
            }

            playerActor.transform.position = playerBasePos;
            Vector3 lookToCourtyard = courtyardFocalPos - playerBasePos;
            lookToCourtyard.y = 0f;
            if (lookToCourtyard.sqrMagnitude > 0.25f)
            {
                playerActor.transform.rotation = Quaternion.LookRotation(lookToCourtyard.normalized, Vector3.up);
            }

            // Attach Scene Camera (even if untagged/orthographic as in Slavica Free 2022 Version) to Rio's FirstPersonCameraPivot
            Transform cameraPivot = playerActor.transform.Find("FirstPersonCameraPivot");
            if (cameraPivot == null)
            {
                var pivotGo = new GameObject("FirstPersonCameraPivot");
                cameraPivot = pivotGo.transform;
                cameraPivot.SetParent(playerActor.transform, worldPositionStays: false);
            }

            cameraPivot.localPosition = new Vector3(0f, 1.6f, 0.12f);
            cameraPivot.localRotation = Quaternion.identity;

            Camera mainCam = Camera.main != null ? Camera.main : Object.FindAnyObjectByType<Camera>();
            if (mainCam == null)
            {
                var camGo = new GameObject("Main Camera");
                mainCam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }

            mainCam.transform.SetParent(cameraPivot, worldPositionStays: false);
            mainCam.transform.localPosition = Vector3.zero;
            mainCam.transform.localRotation = Quaternion.identity;
            mainCam.transform.localScale = Vector3.one;
            mainCam.tag = "MainCamera";
            mainCam.orthographic = false;
            mainCam.fieldOfView = 72f;
            mainCam.nearClipPlane = 0.08f;

            FirstPersonCameraController fpCamController = playerActor.GetComponent<FirstPersonCameraController>();
            if (fpCamController != null)
            {
                AssignPrivateReference(fpCamController, "_playerBody", playerActor.transform);
                AssignPrivateReference(fpCamController, "_cameraPivot", cameraPivot);
                AssignPrivateReference(fpCamController, "_firstPersonCamera", mainCam);
            }

            InputActionAsset inputAsset = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/InputSystem_Actions.inputactions");
            Renderer[] rioRenderers = playerActor.GetComponentsInChildren<Renderer>(includeInactive: true);

            AssignPrivateReference(playerActor, "_playerStatsDefinition", playerStats);
            AssignPrivateReference(playerActor, "_startingWeaponDefinition", startingWeapon);
            AssignPrivateReference(playerActor, "_inputActionsAsset", inputAsset);
            AssignPrivateReference(playerActor, "_cameraPivot", cameraPivot);
            AssignPrivateArray(playerActor, "_firstPersonHiddenRenderers", rioRenderers);

            // ArenaRunBootstrapper
            ArenaRunBootstrapper bootstrapper = Object.FindAnyObjectByType<ArenaRunBootstrapper>();
            if (bootstrapper == null)
            {
                var bootGo = new GameObject("ArenaRunBootstrapper");
                bootstrapper = bootGo.AddComponent<ArenaRunBootstrapper>();
            }

            RunStateController runState = bootstrapper.GetComponent<RunStateController>();
            if (runState == null) runState = bootstrapper.gameObject.AddComponent<RunStateController>();

            RouletteGamblingController gamblingController = bootstrapper.GetComponent<RouletteGamblingController>();
            if (gamblingController == null) gamblingController = bootstrapper.gameObject.AddComponent<RouletteGamblingController>();

            WaveManager waveManager = bootstrapper.GetComponent<WaveManager>();
            if (waveManager == null) waveManager = bootstrapper.gameObject.AddComponent<WaveManager>();

            AllyManager allyManager = bootstrapper.GetComponent<AllyManager>();
            if (allyManager == null) allyManager = bootstrapper.gameObject.AddComponent<AllyManager>();

            GameObject[] allyVisuals =
            {
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Free Medieval 3D People Low Poly Pack/fbx/people_unity/rich_citizzens_2.fbx"),
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Free Medieval 3D People Low Poly Pack/fbx/people_unity/rich_citizzens_3.fbx"),
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Free Medieval 3D People Low Poly Pack/fbx/people_unity/city_dwellers_2.fbx"),
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Free Medieval 3D People Low Poly Pack/fbx/people_unity/peasant_2.fbx"),
                AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Free Medieval 3D People Low Poly Pack/fbx/people_unity/peasant_3.fbx")
            };
            Texture2D allyTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(
                "Assets/Free Medieval 3D People Low Poly Pack/texture/people_texture_map.png");

            AssignPrivateArray(allyManager, "_allyVisualPrefabs", allyVisuals);
            AssignPrivateReference(allyManager, "_allyVisualTexture", allyTexture);

            AssignPrivateReference(playerActor, "_runStateController", runState);
            AssignPrivateReference(bootstrapper, "_playerStatsDefinition", playerStats);
            AssignPrivateReference(bootstrapper, "_startingWeaponDefinition", startingWeapon);
            AssignPrivateReference(bootstrapper, "_gamblingConfig", gamblingConfig);
            AssignPrivateReference(bootstrapper, "_waveProgressionConfig", waveConfig);
            AssignPrivateReference(bootstrapper, "_fallbackEnemyDefinition", fallbackEnemy);
            AssignPrivateReference(bootstrapper, "_weaponDropConfig", weaponDropConfig);
            AssignPrivateReference(bootstrapper, "_runStateController", runState);
            AssignPrivateReference(bootstrapper, "_playerActor", playerActor);
            AssignPrivateReference(bootstrapper, "_gamblingController", gamblingController);
            AssignPrivateReference(bootstrapper, "_waveManager", waveManager);
            AssignPrivateReference(bootstrapper, "_allyManager", allyManager);
            AssignPrivateArray(bootstrapper, "_allyVisualPrefabs", allyVisuals);
            AssignPrivateReference(bootstrapper, "_allyVisualTexture", allyTexture);
            AssignPrivateArray(bootstrapper, "_enemySpawnPoints", spawnTransforms);

            // Bake NavMeshSurface covering the village entrance, courtyard, cobble road, and indoor Guild Hall
            Vector3 navCenter = hasExistingMapEnvironment ? new Vector3(10f, 0f, -14f) : playerBasePos;
            ArenaNavMeshBuilder.EnsureArenaNavMeshBuilt(navCenter, forceRebuild: true);
        }

        private static Vector3 SnapPositionToGround(Vector3 position, float heightOffset)
        {
            // Cast from +4.5m above expected ground (not +45m, which hits roofs, gate archways, and tree canopies)
            Vector3 rayOrigin = new Vector3(position.x, position.y + 4.5f, position.z);
            RaycastHit[] hits = Physics.RaycastAll(rayOrigin, Vector3.down, 18f, ~0, QueryTriggerInteraction.Ignore);
            float bestY = float.MinValue;
            bool found = false;
            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.collider == null || hit.normal.y < 0.55f) continue;
                string objName = hit.collider.gameObject.name;
                if (objName.IndexOf("Roof", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objName.IndexOf("Tree", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objName.IndexOf("Gate", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    objName.IndexOf("Tover", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    continue;
                }

                if (hit.point.y > bestY)
                {
                    bestY = hit.point.y;
                    found = true;
                }
            }

            if (found)
            {
                return new Vector3(position.x, bestY + heightOffset, position.z);
            }

            return new Vector3(position.x, heightOffset, position.z);
        }

        private static void EnsureStartingHealthRegenOnPlayerStats(EntityStatsDefinition playerStats, float minRegenValue)
        {
            if (playerStats == null)
            {
                return;
            }

            var so = new SerializedObject(playerStats);
            SerializedProperty statsProp = so.FindProperty("_stats");
            if (statsProp == null || !statsProp.isArray)
            {
                return;
            }

            for (int i = 0; i < statsProp.arraySize; i++)
            {
                SerializedProperty element = statsProp.GetArrayElementAtIndex(i);
                SerializedProperty statTypeProp = element.FindPropertyRelative("Stat");
                if (statTypeProp != null && statTypeProp.intValue == (int)StatType.HealthRegeneration)
                {
                    SerializedProperty baseValProp = element.FindPropertyRelative("BaseValue");
                    if (baseValProp != null && baseValProp.floatValue < minRegenValue)
                    {
                        baseValProp.floatValue = minRegenValue;
                        so.ApplyModifiedPropertiesWithoutUndo();
                        EditorUtility.SetDirty(playerStats);
                    }
                    break;
                }
            }
        }

        private static EnemyDefinition CreateOrUpdateEnemyAsset(
            string assetPath,
            string id,
            string displayName,
            EnemyArchetypeCategory category,
            string visualModelPath,
            float baseHealth,
            float baseDamage,
            float baseArmor,
            float baseMoveSpeed,
            int baseGold)
        {
            EnemyDefinition def = CreateOrLoadAsset(
                assetPath,
                () => EnemyDefinition.CreateRuntimeDefault(id, displayName, category, baseHealth, baseDamage, baseArmor, baseMoveSpeed, baseGold));

            GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(visualModelPath);
            Texture2D paletteTex = AssetDatabase.LoadAssetAtPath<Texture2D>(
                "Assets/Free Medieval 3D People Low Poly Pack/texture/people_texture_map.png");
            AssignPrivateReference(def, "_visualPrefab", modelAsset);
            AssignPrivateReference(def, "_visualTexture", paletteTex);
            return def;
        }

        private static T CreateOrLoadAsset<T>(string path, System.Func<T> factory) where T : ScriptableObject
        {
            T existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null)
            {
                return existing;
            }

            T created = factory();
            AssetDatabase.CreateAsset(created, path);
            return created;
        }

        private static void AssignPrivateReference(Object target, string fieldName, Object value)
        {
            if (target == null) return;
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(fieldName);
            if (prop != null)
            {
                prop.objectReferenceValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void AssignPrivateArray<T>(Object target, string fieldName, T[] values) where T : Object
        {
            if (target == null || values == null) return;
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(fieldName);
            if (prop != null && prop.isArray)
            {
                prop.arraySize = values.Length;
                for (int i = 0; i < values.Length; i++)
                {
                    prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
                }

                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void AssignPrivateList(Object target, string fieldName, List<WaveArchetypeEntry> entries)
        {
            if (target == null || entries == null) return;
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(fieldName);
            if (prop != null && prop.isArray)
            {
                prop.arraySize = entries.Count;
                for (int i = 0; i < entries.Count; i++)
                {
                    SerializedProperty element = prop.GetArrayElementAtIndex(i);
                    element.FindPropertyRelative("EnemyDefinition").objectReferenceValue = entries[i].EnemyDefinition;
                    element.FindPropertyRelative("UnlockWave").intValue = entries[i].UnlockWave;
                    element.FindPropertyRelative("SelectionWeight").intValue = entries[i].SelectionWeight;
                    element.FindPropertyRelative("IsBoss").boolValue = entries[i].IsBoss;
                }

                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void EnsureFolderExists(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath))
            {
                return;
            }

            int lastSlash = folderPath.LastIndexOf('/');
            string parent = folderPath.Substring(0, lastSlash);
            string name = folderPath.Substring(lastSlash + 1);
            AssetDatabase.CreateFolder(parent, name);
        }

        private static WeaponDropConfig CreateOrUpdateWeaponArsenalAndDropConfig()
        {
            const string prefabDir = "Assets/VertexModeler/LowpolyMedievalWeaponPack/Prefab";
            const string weaponsDir = DataFolder + "/Weapons";

            var specs = new[]
            {
                // Falchions: Fast, high-crit agile blades
                ("Weapon_Falchion_001", "Militia Falchion", "Falchion.001.prefab", WeaponRarity.Common, 14f, 1.00f, 0.08f, 0.15f, 2.5f, 0.08f, 0.13f, 0.16f, 1, new Vector3(0f, 0f, 1.25f), new Vector3(1.15f, 1.0f, 1.45f)),
                ("Weapon_Falchion_002", "Raider's Falchion", "Falchion.002.prefab", WeaponRarity.Uncommon, 18f, 1.08f, 0.12f, 0.25f, 2.8f, 0.08f, 0.13f, 0.15f, 1, new Vector3(0f, 0f, 1.30f), new Vector3(1.20f, 1.0f, 1.50f)),
                ("Weapon_Falchion_003", "Butcher's Crescent", "Falchion.003.prefab", WeaponRarity.Rare, 22f, 1.15f, 0.16f, 0.35f, 3.0f, 0.07f, 0.13f, 0.15f, 1, new Vector3(0f, 0f, 1.35f), new Vector3(1.25f, 1.0f, 1.55f)),

                // Arming Swords: Balanced duelist blades
                ("Weapon_Sword_001", "Squire's Broadsword", "Sword.001.prefab", WeaponRarity.Common, 16f, 1.02f, 0.05f, 0.15f, 3.0f, 0.10f, 0.15f, 0.19f, 1, new Vector3(0f, 0f, 1.35f), new Vector3(1.20f, 1.0f, 1.60f)),
                ("Weapon_Sword_002", "Templar Arming Sword", "Sword.002.prefab", WeaponRarity.Uncommon, 20f, 1.08f, 0.07f, 0.25f, 3.2f, 0.10f, 0.15f, 0.18f, 1, new Vector3(0f, 0f, 1.40f), new Vector3(1.25f, 1.0f, 1.65f)),
                ("Weapon_Sword_003", "Duelist's Edge", "Sword.003.prefab", WeaponRarity.Rare, 23f, 1.14f, 0.11f, 0.35f, 3.2f, 0.09f, 0.14f, 0.17f, 1, new Vector3(0f, 0f, 1.42f), new Vector3(1.25f, 1.0f, 1.70f)),
                ("Weapon_Sword_004", "Silverguard Blade", "Sword.004.prefab", WeaponRarity.Rare, 25f, 1.18f, 0.10f, 0.40f, 3.5f, 0.10f, 0.15f, 0.18f, 1, new Vector3(0f, 0f, 1.45f), new Vector3(1.30f, 1.0f, 1.75f)),
                ("Weapon_Sword_005", "Crimson Baron Sword", "Sword.005.prefab", WeaponRarity.Epic, 29f, 1.24f, 0.14f, 0.50f, 3.8f, 0.09f, 0.15f, 0.17f, 1, new Vector3(0f, 0f, 1.48f), new Vector3(1.35f, 1.0f, 1.80f)),
                ("Weapon_Sword_008", "Sovereign's Oath", "Sword.008.prefab", WeaponRarity.Legendary, 34f, 1.32f, 0.18f, 0.65f, 4.2f, 0.08f, 0.15f, 0.16f, 1, new Vector3(0f, 0f, 1.55f), new Vector3(1.40f, 1.05f, 1.90f)),

                // Heavy Longsword
                ("Weapon_LongSword_002", "Executioner's Greatsword", "LongSword.002.prefab", WeaponRarity.Epic, 32f, 1.30f, 0.08f, 0.45f, 4.8f, 0.15f, 0.18f, 0.24f, 1, new Vector3(0f, 0f, 1.65f), new Vector3(1.45f, 1.05f, 2.00f)),

                // Mace & Langets: Crushing high-knockback weapons
                ("Weapon_Mace_001", "Iron Skullcracker Mace", "Mace.001.prefab", WeaponRarity.Uncommon, 22f, 1.15f, 0.04f, 0.20f, 6.5f, 0.15f, 0.16f, 0.24f, 1, new Vector3(0f, 0f, 1.30f), new Vector3(1.25f, 1.05f, 1.50f)),
                ("Weapon_Langets_001", "Breacher's War-Maul", "Langets.001.prefab", WeaponRarity.Rare, 28f, 1.24f, 0.06f, 0.35f, 7.2f, 0.17f, 0.17f, 0.26f, 1, new Vector3(0f, 0f, 1.50f), new Vector3(1.35f, 1.05f, 1.75f)),
                ("Weapon_Langets_002", "Vanguard Shatterer", "Langets.002.prefab", WeaponRarity.Epic, 33f, 1.32f, 0.09f, 0.50f, 8.0f, 0.16f, 0.17f, 0.25f, 1, new Vector3(0f, 0f, 1.55f), new Vector3(1.40f, 1.05f, 1.85f)),

                // Poleaxes: Extended reach heavy cleave weapons
                ("Weapon_Poleaxe_001", "Watchman's Halberd", "Poleaxe.001.prefab", WeaponRarity.Uncommon, 21f, 1.14f, 0.04f, 0.20f, 4.5f, 0.17f, 0.18f, 0.26f, 1, new Vector3(0f, 0f, 1.85f), new Vector3(1.35f, 1.05f, 2.25f)),
                ("Weapon_Poleaxe_002", "Ironwood Poleaxe", "Poleaxe.002.prefab", WeaponRarity.Rare, 25f, 1.22f, 0.06f, 0.30f, 4.8f, 0.17f, 0.18f, 0.25f, 1, new Vector3(0f, 0f, 1.90f), new Vector3(1.40f, 1.05f, 2.30f)),
                ("Weapon_Poleaxe_003", "Knight-Reaver Glaive", "Poleaxe.003.prefab", WeaponRarity.Rare, 27f, 1.26f, 0.08f, 0.35f, 5.0f, 0.16f, 0.18f, 0.24f, 1, new Vector3(0f, 0f, 1.95f), new Vector3(1.45f, 1.05f, 2.35f)),
                ("Weapon_Poleaxe_004", "Blood-Sworn Bec", "Poleaxe.004.prefab", WeaponRarity.Epic, 31f, 1.34f, 0.10f, 0.45f, 5.5f, 0.16f, 0.18f, 0.24f, 1, new Vector3(0f, 0f, 2.00f), new Vector3(1.50f, 1.10f, 2.45f)),
                ("Weapon_Poleaxe_005", "Cathedral Executioner", "Poleaxe.005.prefab", WeaponRarity.Epic, 33f, 1.38f, 0.11f, 0.55f, 5.8f, 0.15f, 0.18f, 0.23f, 1, new Vector3(0f, 0f, 2.05f), new Vector3(1.50f, 1.10f, 2.50f)),
                ("Weapon_Poleaxe_006", "Usurper's War-Scythe", "Poleaxe.006.prefab", WeaponRarity.Legendary, 36f, 1.46f, 0.14f, 0.65f, 6.2f, 0.14f, 0.18f, 0.22f, 1, new Vector3(0f, 0f, 2.15f), new Vector3(1.55f, 1.10f, 2.60f)),
                ("Weapon_Poleaxe_007", "Godslayer Poleaxe", "Poleaxe.007.prefab", WeaponRarity.Legendary, 38f, 1.52f, 0.15f, 0.70f, 6.5f, 0.15f, 0.18f, 0.23f, 2, new Vector3(0f, 0f, 2.20f), new Vector3(1.60f, 1.10f, 2.70f))
            };

            var droppableList = new List<WeaponDefinition>(specs.Length);
            for (int i = 0; i < specs.Length; i++)
            {
                var s = specs[i];
                string assetPath = $"{weaponsDir}/{s.Item1}.asset";
                WeaponDefinition def = CreateOrLoadAsset(
                    assetPath,
                    () => WeaponDefinition.CreateRuntimeDefault(
                        displayName: s.Item2,
                        bonusBaseDamage: s.Item5,
                        windupDuration: s.Item10,
                        activeDuration: s.Item11,
                        recoveryDuration: s.Item12,
                        maxHitsPerTargetPerSwing: s.Item13,
                        rarity: s.Item4,
                        damageMultiplier: s.Item6,
                        bonusCriticalChance: s.Item7,
                        bonusCriticalDamage: s.Item8,
                        knockbackForce: s.Item9,
                        hitboxLocalOffset: s.Item14,
                        hitboxBoxSize: s.Item15));

                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{prefabDir}/{s.Item3}");
                AssignPrivateReference(def, "_visualPrefab", prefab);
                droppableList.Add(def);
            }

            WeaponDropConfig dropConfig = CreateOrLoadAsset(
                $"{DataFolder}/WeaponDropConfig.asset",
                () => WeaponDropConfig.CreateRuntimeDefault(droppableList));

            var so = new SerializedObject(dropConfig);
            SerializedProperty listProp = so.FindProperty("_droppableWeapons");
            if (listProp != null && listProp.isArray)
            {
                listProp.arraySize = droppableList.Count;
                for (int i = 0; i < droppableList.Count; i++)
                {
                    listProp.GetArrayElementAtIndex(i).objectReferenceValue = droppableList[i];
                }
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            return dropConfig;
        }
    }
}
