using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OnlyUp.EditorTools
{
    public static class OnlyUpLevelGenerator
    {
        private const string ModularPrefabDir  = "Assets/Prefabs/Modular";
        private const string HousePrefabDir    = "Assets/Prefabs/Houses";
        private const string ArenaModelDir     = "Assets/Models/Arena";
        private const string ArenaMatDir       = "Assets/Materials/Arena";
        private const string ArenaPrefabDir    = "Assets/Prefabs/Arena";
        private const string GameplayPrefabDir = "Assets/Prefabs/Gameplay";
        private const string GameplayMatDir    = "Assets/Materials/Gameplay";
        private const string ScenePath         = "Assets/Scenes/OnlyUp_2KM.unity";

        private const float SummitAltitude = 2000f;
        private const float ChunkHeight    = 50f;
        private const int   ChunkCount     = 40; // 40 * 50m = 2000m

        // Uniform big platform size (~10m x 10m) so all platforms match the large platform scale
        private const float BigPlatformScaleXZ = 2.5f;  // 4m * 2.5 = 10m x 10m
        private const float BigPlatformCornerR = 7.07f; // 0.5 * sqrt(10^2 + 10^2)
        private const float MinObjectGap       = 16.0f; // Extra-wide spacious air gap between every single pair of separate objects across the 2KM climb

        // Colosseum summit constants (3x larger again -> monumental ~1680m-wide colosseum!)
        private const float ColosseumScale     = 840f;  // ~1680m wide (outer radius = 840m)
        private const float ColosseumRadius    = 840f;
        private const float ColosseumFloorNorm = 0.20f; // sandy floor height above bottom

        private struct HouseAssetInfo
        {
            public GameObject prefab;
            public Vector3 size;
            public float minY;
        }

        private struct PlacedVolume
        {
            public string tag;
            public Vector3 center;
            public float radius;
            public float minY;
            public float maxY;
        }

        [MenuItem("Tools/OnlyUp/5. Create Gameplay Prefabs Only")]
        public static void CreateGameplayPrefabs()
        {
            Directory.CreateDirectory(GameplayPrefabDir);
            Directory.CreateDirectory(GameplayMatDir);

            Material matBody   = EnsureMat("Mat_PlayerBody",  new Color(0.22f, 0.56f, 0.92f), 0.35f);
            Material matHead   = EnsureMat("Mat_PlayerHead",  new Color(0.95f, 0.84f, 0.72f), 0.25f);
            Material matAccent = EnsureMat("Mat_PlayerPack",  new Color(0.95f, 0.48f, 0.16f), 0.30f);
            Material matDark   = EnsureMat("Mat_PlayerDark",  new Color(0.16f, 0.18f, 0.22f), 0.40f);
            Material matBounce = EnsureMat("Mat_BouncePad",   new Color(0.15f, 0.95f, 0.75f), 0.65f);
            Material matCheck  = EnsureMat("Mat_Checkpoint",  new Color(0.15f, 0.72f, 1.00f), 0.50f);
            Material matGold   = EnsureMat("Mat_SummitGold",  new Color(1.00f, 0.82f, 0.22f), 0.75f);
            EnsureMat("Mat_StartPlaza", new Color(0.32f, 0.36f, 0.42f), 0.20f);

            CreatePlayerRigPrefab(matBody, matHead, matAccent, matDark);
            CreateCheckpointPrefab(matDark, matCheck);
            CreateBouncePadPrefab(matDark, matBounce);
            CreateMovingPlatformPrefab();
            CreateRotatingGearPrefab();
            CreateSummitBeaconPrefab(matDark, matGold);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[OnlyUpGenerator] Gameplay prefabs saved to {GameplayPrefabDir}");
        }

        [MenuItem("Tools/OnlyUp/7. Import & Place Dueling Arena at 2KM Summit")]
        public static void ImportAndPlaceSummitArena()
        {
            GameObject arenaPrefab = EnsureSummitArenaPrefab();
            if (arenaPrefab == null)
            {
                Debug.LogError($"[OnlyUpGenerator] Could not find Ancient_Colosseum.fbx in {ArenaModelDir}");
                return;
            }

            if (!File.Exists(ScenePath))
            {
                Debug.LogWarning($"[OnlyUpGenerator] {ScenePath} not found; building full 2KM level...");
                Build2KMLevel();
                return;
            }

            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            SummitGoal goal = Object.FindFirstObjectByType<SummitGoal>();
            if (goal == null)
            {
                Debug.LogError("[OnlyUpGenerator] Could not find SummitGoal / SummitBeacon in OnlyUp_2KM.unity");
                return;
            }

            Transform summitTr = goal.transform;
            Transform chunkParent = summitTr.parent != null ? summitTr.parent : null;

            // Remove previously placed summit arena parts
            if (chunkParent != null)
            {
                foreach (string name in new[] { "Summit_Ancient_Colosseum", "Summit_Arena_ApproachBridge", "Summit_SolidArenaFloor", "Summit_OuterSolidBase" })
                {
                    var old = chunkParent.Find(name);
                    if (old != null) Object.DestroyImmediate(old.gameObject);
                }
            }

            // Find the last climb platform before the summit to compute clean approach direction & base platform Y
            Vector3 toIncoming = -Vector3.forward;
            Vector3 lastPlatPos = summitTr.position - Vector3.forward * 90f;
            float approachPlatformY = SummitAltitude;
            if (chunkParent != null)
            {
                float bestDist = float.MaxValue;
                foreach (Transform child in chunkParent)
                {
                    if (child == summitTr || child.name.StartsWith("Summit_")) continue;
                    if (child.position.y < SummitAltitude - 12f) continue;
                    float d = Vector3.Distance(child.position, summitTr.position);
                    if (d > 1.5f && d < bestDist)
                    {
                        bestDist = d;
                        lastPlatPos = child.position;
                        approachPlatformY = Mathf.Max(SummitAltitude - 1.5f, child.position.y);
                        Vector3 diff = child.position - summitTr.position;
                        diff.y = 0f;
                        if (diff.sqrMagnitude > 0.01f) toIncoming = diff.normalized;
                    }
                }
            }

            // Ensure SummitBeacon is far enough from the last climb object so approach bridge + 1680m arena have full spacious gaps
            Vector3 flatDiff = new Vector3(summitTr.position.x - lastPlatPos.x, 0f, summitTr.position.z - lastPlatPos.z);
            float neededDist = 10.0f + MinObjectGap + 2.0f + (BigPlatformCornerR * 2f) + 18.5f + ColosseumRadius;
            if (flatDiff.magnitude < neededDist)
            {
                Vector3 forwardDir = -toIncoming;
                summitTr.position = new Vector3(
                    lastPlatPos.x + forwardDir.x * neededDist,
                    approachPlatformY,
                    lastPlatPos.z + forwardDir.z * neededDist
                );
            }

            PlaceArenaAtSummit(arenaPrefab, summitTr, toIncoming, approachPlatformY, chunkParent);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"[OnlyUpGenerator] Placed elevated 1680m Ancient_Colosseum above approach platform at {summitTr.position} in {ScenePath}!");
        }

        private static GameObject EnsureSummitArenaPrefab()
        {
            string fbxPath = $"{ArenaModelDir}/Ancient_Colosseum.fbx";
            if (!File.Exists(fbxPath)) return null;

            AssetDatabase.Refresh();
            Directory.CreateDirectory(ArenaMatDir);
            Directory.CreateDirectory(ArenaPrefabDir);

            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (model == null) return null;

            // Locate 2048px Albedo, Normal, and AO textures in .fbm folder and apply crisp import settings
            string albedoPath = $"{ArenaModelDir}/Ancient_Colosseum.fbm/Ancient_Colosseum_texture.png";
            string normalPath = $"{ArenaModelDir}/Ancient_Colosseum.fbm/Ancient_Colosseum_normal.png";
            string aoPath     = $"{ArenaModelDir}/Ancient_Colosseum.fbm/Ancient_Colosseum_ao.png";

            BuildTools.ConfigureCrispTextureImporter(albedoPath, false, false);
            BuildTools.ConfigureCrispTextureImporter(normalPath, true, false);
            BuildTools.ConfigureCrispTextureImporter(aoPath, false, true);

            Texture2D tex       = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath);
            Texture2D normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
            Texture2D aoTex     = AssetDatabase.LoadAssetAtPath<Texture2D>(aoPath);
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");

            string matPath = $"{ArenaMatDir}/Mat_Ancient_Colosseum.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                mat = new Material(litShader);
                AssetDatabase.CreateAsset(mat, matPath);
            }
            if (tex != null)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
                if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            }
            if (mat.HasProperty("_BaseColor"))  mat.SetColor("_BaseColor", Color.white);
            if (mat.HasProperty("_Color"))      mat.SetColor("_Color", Color.white);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.12f);
            if (normalTex != null && mat.HasProperty("_BumpMap"))
            {
                mat.SetTexture("_BumpMap", normalTex);
                if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", 1.15f);
                mat.EnableKeyword("_NORMALMAP");
            }
            if (aoTex != null && mat.HasProperty("_OcclusionMap"))
            {
                mat.SetTexture("_OcclusionMap", aoTex);
                if (mat.HasProperty("_OcclusionStrength")) mat.SetFloat("_OcclusionStrength", 0.55f);
                mat.EnableKeyword("_OCCLUSIONMAP");
            }
            EditorUtility.SetDirty(mat);

            GameObject root = new GameObject("Ancient_Colosseum");
            GameObject child = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            child.name = "Mesh";
            child.transform.localPosition = Vector3.zero;
            child.transform.localScale = Vector3.one;

            foreach (MeshRenderer mr in child.GetComponentsInChildren<MeshRenderer>())
            {
                Material[] mats = new Material[mr.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                mr.sharedMaterials = mats;
            }
            foreach (MeshFilter mf in child.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                foreach (Collider c in mf.gameObject.GetComponents<Collider>())
                {
                    Object.DestroyImmediate(c);
                }
                var mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                mc.convex = false;
            }

            string prefabPath = $"{ArenaPrefabDir}/Ancient_Colosseum.prefab";
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            Debug.Log($"[OnlyUpGenerator] Saved upright summit arena prefab: {prefabPath}");
            return saved;
        }

        private static void PlaceArenaAtSummit(GameObject arenaPrefab, Transform summitBeacon, Vector3 dirToIncoming, float approachPlatformY, Transform parent)
        {
            dirToIncoming.y = 0f;
            if (dirToIncoming.sqrMagnitude < 0.01f) dirToIncoming = -Vector3.forward;
            dirToIncoming.Normalize();

            // Dueling Arena sits HIGHER than the approach platform:
            // Approach platform top = approachPlatformY (~2000m)
            // Arena bottom sits at approachPlatformY + 1.6m (easily jumpable onto front stone stairs!),
            // so the entire Colosseum rises majestically above the approach platform and its sandy arena floor sits ~15.6m higher!
            float arenaBottomY = approachPlatformY + 1.6f;
            float sandyFloorY  = arenaBottomY + ColosseumFloorNorm * ColosseumScale;

            Vector3 arenaCenterXZ = new Vector3(summitBeacon.position.x, 0f, summitBeacon.position.z);
            Vector3 arenaPos = new Vector3(arenaCenterXZ.x, arenaBottomY, arenaCenterXZ.z);
            Quaternion arenaRot = Quaternion.LookRotation(dirToIncoming, Vector3.up);

            var arenaGo = PlacePrefab(arenaPrefab, arenaPos, arenaRot, Vector3.one * ColosseumScale, parent);
            arenaGo.name = "Summit_Ancient_Colosseum";

            // Move SummitBeacon up onto the elevated sandy arena floor
            summitBeacon.position = new Vector3(arenaCenterXZ.x, sandyFloorY, arenaCenterXZ.z);

            // 1. Invisible thick solid floor collider right at the elevated sandy arena floor (Renderer hidden so real textured interior shows)
            var solidFloor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            solidFloor.name = "Summit_SolidArenaFloor";
            solidFloor.transform.SetParent(parent, false);
            solidFloor.transform.position = new Vector3(arenaCenterXZ.x, sandyFloorY - 10.15f, arenaCenterXZ.z);
            solidFloor.transform.localScale = new Vector3(ColosseumScale * 1.24f, 10.0f, ColosseumScale * 1.24f);
            var cap = solidFloor.GetComponent<Collider>();
            if (cap != null) Object.DestroyImmediate(cap);
            var floorMc = solidFloor.AddComponent<MeshCollider>();
            floorMc.sharedMesh = solidFloor.GetComponent<MeshFilter>().sharedMesh;
            floorMc.convex = true;
            solidFloor.GetComponent<Renderer>().enabled = false;

            // 2. Full-width invisible solid foundation beneath the entire 1680m colosseum base & stairs (impossible to fall through)
            var outerBase = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            outerBase.name = "Summit_OuterSolidBase";
            outerBase.transform.SetParent(parent, false);
            outerBase.transform.position = new Vector3(arenaCenterXZ.x, arenaBottomY - 15.0f, arenaCenterXZ.z);
            outerBase.transform.localScale = new Vector3(ColosseumScale * 1.92f, 15.0f, ColosseumScale * 1.92f);
            var outerCap = outerBase.GetComponent<Collider>();
            if (outerCap != null) Object.DestroyImmediate(outerCap);
            var outerMc = outerBase.AddComponent<MeshCollider>();
            outerMc.sharedMesh = outerBase.GetComponent<MeshFilter>().sharedMesh;
            outerMc.convex = true;
            outerBase.GetComponent<Renderer>().enabled = false;

            // 3. Secondary thick solid BoxCollider under the sandy center
            var deck = summitBeacon.Find("SummitDeck");
            if (deck != null)
            {
                float deckW = ColosseumScale * 1.20f;
                deck.localScale = new Vector3(deckW, 12.0f, deckW);
                deck.localPosition = new Vector3(0f, -6.15f, 0f);
                var deckRenderer = deck.GetComponent<Renderer>();
                if (deckRenderer != null) deckRenderer.enabled = false;
            }

            // Expand victory trigger to cover the entire elevated circular sandy arena floor
            var goalTrigger = summitBeacon.GetComponent<BoxCollider>();
            if (goalTrigger != null)
            {
                float trigW = ColosseumScale * 1.15f;
                goalTrigger.center = new Vector3(0f, 24.0f, 0f);
                goalTrigger.size = new Vector3(trigW, 48.0f, trigW);
            }

            // Approach platform: SAME uniform big size (10m x 10m), positioned LOWER than the arena and cleanly separated!
            GameObject pPlatform = LoadPrefab($"{ModularPrefabDir}/Mod_Platform_4x4.prefab");
            if (pPlatform != null)
            {
                float bridgeDist = ColosseumRadius + BigPlatformCornerR + 18.5f; // 840 + 7.07 + 18.5 = 865.57m -> wide 18.5m jump gap!
                Vector3 stairEntryPos = new Vector3(arenaCenterXZ.x, approachPlatformY, arenaCenterXZ.z) + dirToIncoming * bridgeDist;
                var bridge = PlacePrefab(
                    pPlatform,
                    stairEntryPos,
                    Quaternion.LookRotation(-dirToIncoming, Vector3.up),
                    new Vector3(BigPlatformScaleXZ, 1f, BigPlatformScaleXZ),
                    parent
                );
                bridge.name = "Summit_Arena_ApproachBridge";
            }
        }

        [MenuItem("Tools/OnlyUp/6. Build 2KM House-Based Level (OnlyUp_2KM)")]
        public static void Build2KMLevel()
        {
            CreateGameplayPrefabs();
            EnsureHouseMeshColliders();

            GameObject pPlatform  = LoadPrefab($"{ModularPrefabDir}/Mod_Platform_4x4.prefab");
            GameObject pContainer = LoadPrefab($"{ModularPrefabDir}/Mod_Container_6m.prefab");
            GameObject pBeam      = LoadPrefab($"{ModularPrefabDir}/Mod_Beam_4m.prefab");
            GameObject pPipe      = LoadPrefab($"{ModularPrefabDir}/Mod_Pipe_4m.prefab");

            GameObject pPlayer    = LoadPrefab($"{GameplayPrefabDir}/PlayerRig.prefab");
            GameObject pCheck     = LoadPrefab($"{GameplayPrefabDir}/CheckpointFlag.prefab");
            GameObject pBounce    = LoadPrefab($"{GameplayPrefabDir}/BouncePad.prefab");
            GameObject pMoving    = LoadPrefab($"{GameplayPrefabDir}/MovingPlatform.prefab");
            GameObject pGear      = LoadPrefab($"{GameplayPrefabDir}/RotatingGear.prefab");
            GameObject pSummit    = LoadPrefab($"{GameplayPrefabDir}/SummitBeacon.prefab");

            List<HouseAssetInfo> houses = LoadAndMeasureHouses();
            if (houses.Count == 0)
            {
                Debug.LogError("[OnlyUpGenerator] No house prefabs found in Assets/Prefabs/Houses! Run '3. Import All Houses' first.");
                return;
            }

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Lighting
            var lightGo = new GameObject("Directional Light");
            var dirLight = lightGo.AddComponent<Light>();
            dirLight.type = LightType.Directional;
            dirLight.intensity = 1.25f;
            dirLight.shadows = LightShadows.Soft;
            lightGo.transform.rotation = Quaternion.Euler(48f, -35f, 0f);

            // Player & Camera
            var playerGo = (GameObject)PrefabUtility.InstantiatePrefab(pPlayer);
            playerGo.name = "Player";
            playerGo.transform.position = new Vector3(0f, 0.2f, 0f);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.2f;
            cam.farClipPlane = 6000f;
            camGo.AddComponent<AudioListener>();
            var orbit = camGo.AddComponent<ThirdPersonOrbitCamera>();
            orbit.target = playerGo.transform;

            var playerCtrl = playerGo.GetComponent<OnlyUpPlayerController>();
            playerCtrl.cameraTransform = camGo.transform;

            // World Root + 40 vertical chunks (50m each)
            var worldRoot = new GameObject("World_2KM");
            var chunkRoots = new Transform[ChunkCount];
            var chunkEntries = new List<HeightChunkStreamer.ChunkEntry>(ChunkCount);

            for (int i = 0; i < ChunkCount; i++)
            {
                float minY = i * ChunkHeight;
                float maxY = (i + 1) * ChunkHeight;
                var cGo = new GameObject($"Chunk_{i:00}_{minY:0000}m");
                cGo.transform.SetParent(worldRoot.transform, false);
                chunkRoots[i] = cGo.transform;
                chunkEntries.Add(new HeightChunkStreamer.ChunkEntry
                {
                    root = cGo,
                    minY = minY,
                    maxY = maxY,
                    alwaysActive = (i == 0 || i == ChunkCount - 1)
                });
            }

            Transform GetChunk(float y)
            {
                int idx = Mathf.Clamp(Mathf.FloorToInt(y / ChunkHeight), 0, ChunkCount - 1);
                return chunkRoots[idx];
            }

            // Universal 3D clearance registry for EVERY placed object (buildings + platforms + gimmicks + plaza + summit)
            var placedVolumes = new List<PlacedVolume>(1200);

            bool HasClearanceFromAll(Vector3 centerXZ, float radius, float minY, float maxY, float requiredGap)
            {
                for (int i = placedVolumes.Count - 1; i >= 0; i--)
                {
                    PlacedVolume v = placedVolumes[i];
                    if (maxY + 2.5f < v.minY || minY - 2.5f > v.maxY) continue;

                    float dx = centerXZ.x - v.center.x;
                    float dz = centerXZ.z - v.center.z;
                    float minDist = radius + v.radius + requiredGap;
                    if (dx * dx + dz * dz < minDist * minDist)
                    {
                        return false;
                    }
                }
                return true;
            }

            bool HasSweepClearance(Vector3 startPos, Vector3 travel, float radius, float heightOffsetDown, float heightOffsetUp, float requiredGap)
            {
                const int samples = 5;
                for (int s = 0; s <= samples; s++)
                {
                    Vector3 p = startPos + travel * (s / (float)samples);
                    if (!HasClearanceFromAll(new Vector3(p.x, 0f, p.z), radius, p.y - heightOffsetDown, p.y + heightOffsetUp, requiredGap))
                    {
                        return false;
                    }
                }
                return true;
            }

            Vector3 ResolveClearPosition(Vector3 originXZ, Vector3 baseDir, float centerDist, float radius, float minY, float maxY, float requiredGap, out Vector3 finalDir)
            {
                Vector3 candidate = originXZ + baseDir * centerDist;
                if (HasClearanceFromAll(candidate, radius, minY, maxY, requiredGap))
                {
                    finalDir = baseDir;
                    return candidate;
                }

                for (int attempt = 1; attempt <= 14; attempt++)
                {
                    float yawOffset = (attempt % 2 == 1 ? 1f : -1f) * ((attempt + 1) / 2) * 16f;
                    Vector3 altDir = (Quaternion.Euler(0f, yawOffset, 0f) * baseDir).normalized;
                    Vector3 altXZ = originXZ + altDir * (centerDist + attempt * 0.45f);
                    if (HasClearanceFromAll(altXZ, radius, minY, maxY, requiredGap))
                    {
                        finalDir = altDir;
                        return altXZ;
                    }
                }

                // Fallback: push strictly radially outward into open air
                Vector3 radialOut = originXZ.sqrMagnitude > 1f ? originXZ.normalized : baseDir;
                for (int extra = 1; extra <= 8; extra++)
                {
                    Vector3 outXZ = originXZ + radialOut * (centerDist + extra * 3.0f);
                    if (HasClearanceFromAll(outXZ, radius, minY, maxY, requiredGap))
                    {
                        finalDir = radialOut;
                        return outXZ;
                    }
                }

                finalDir = radialOut;
                return originXZ + radialOut * (centerDist + 10f);
            }

            // Circular Starting Plaza at Y = 0 (diameter 26m -> exact radius 13.0m in every direction)
            BuildStartingPlaza(chunkRoots[0], pCheck);
            placedVolumes.Add(new PlacedVolume
            {
                tag = "StartingPlaza",
                center = Vector3.zero,
                radius = 13.0f,
                minY = -2.0f,
                maxY = 1.0f
            });

            // Deterministic RNG cycling cleanly through all 32 houses
            var rng = new System.Random(20262005);
            var houseDeck = new List<int>();
            HouseAssetInfo NextHouse()
            {
                if (houseDeck.Count == 0)
                {
                    for (int i = 0; i < houses.Count; i++) houseDeck.Add(i);
                    for (int i = houseDeck.Count - 1; i > 0; i--)
                    {
                        int j = rng.Next(i + 1);
                        (houseDeck[i], houseDeck[j]) = (houseDeck[j], houseDeck[i]);
                    }
                }
                int last = houseDeck[houseDeck.Count - 1];
                houseDeck.RemoveAt(houseDeck.Count - 1);
                return houses[last];
            }

            // Start from the 26m circular starting plaza (exact radius 13.0m) heading straight forward (+Z)
            Vector3 curTop = new Vector3(0f, 0.0f, 0.0f);
            float curRoofPeakY = 0.0f; // True highest point of current object so rooftop BouncePads NEVER get buried inside pitched roofs!
            float curRadius = 13.0f;
            float spiralAngle = Mathf.PI * 0.5f - 0.16f;

            int totalClimbHouses = 0;
            int totalMergedPairs = 0;
            int totalInsertedHouses = 0;
            int totalPlatforms = 0;
            int totalSlantedPlatforms = 0;
            int totalGimmicks = 0;
            float maxNormalEdgeGap = 0f;
            int clusterIndex = 0;

            // Helper: BUILDING-FIRST gap filler! If ANY non-BouncePad hop ended up wider than MaxSafeNormalGap (26.0m),
            // automatically insert 1+ proportionally sized stepping-stone building(s) dead-center between the two edges!
            const float MaxSafeNormalGap = 26.0f;
            void BridgeLargeGapWithBuildings(Vector3 fromTop, float fromR, Vector3 toTop, float toR)
            {
                Vector3 fromXZ = new Vector3(fromTop.x, 0f, fromTop.z);
                Vector3 toXZ   = new Vector3(toTop.x, 0f, toTop.z);
                Vector3 diffXZ = toXZ - fromXZ;
                float totalDist = diffXZ.magnitude;
                float edgeGap = totalDist - (fromR + toR);
                if (edgeGap <= MaxSafeNormalGap || totalDist < 0.01f)
                {
                    if (edgeGap > maxNormalEdgeGap) maxNormalEdgeGap = edgeGap;
                    return;
                }

                Vector3 dirXZ  = diffXZ / totalDist;
                Vector3 perpXZ = new Vector3(-dirXZ.z, 0f, dirXZ.x);
                Vector3 edgeStartXZ = fromXZ + dirXZ * fromR;
                Vector3 edgeEndXZ   = toXZ   - dirXZ * toR;

                // Subdivide edge-to-edge air gap so every sub-gap stays wide & spacious (~9m-20m) with real buildings
                int midCount = Mathf.Max(1, Mathf.CeilToInt(edgeGap / 26.0f) - 1);
                float maxAllowedMidR = Mathf.Clamp((edgeGap - (midCount + 1) * 8.5f) / (2f * midCount), 2.4f, 4.8f);
                Vector3 prevTop = fromTop;
                float prevPeakY = Mathf.Max(fromTop.y, curRoofPeakY);
                float prevR = fromR;

                float[] lateralOffsets = { 0f, 3.5f, -3.5f, 6.5f, -6.5f };
                float[] scaleTries     = { 1.0f, 0.80f };

                for (int m = 1; m <= midCount; m++)
                {
                    float frac = m / (float)(midCount + 1);
                    Vector3 baseMidXZ = Vector3.Lerp(edgeStartXZ, edgeEndXZ, frac);
                    float midY = Mathf.Lerp(fromTop.y, toTop.y, frac);

                    HouseAssetInfo midHouse = NextHouse();
                    float rawDiagR = 0.5f * Mathf.Sqrt(midHouse.size.x * midHouse.size.x + midHouse.size.z * midHouse.size.z);
                    float scaleByHeight = Mathf.Lerp(6.2f, 8.8f, (float)rng.NextDouble()) / Mathf.Max(0.25f, midHouse.size.y);
                    float scaleByGap    = maxAllowedMidR / Mathf.Max(0.25f, rawDiagR);
                    float baseScale = Mathf.Min(scaleByHeight, scaleByGap);

                    bool placedBuilding = false;
                    for (int si = 0; si < scaleTries.Length && !placedBuilding; si++)
                    {
                        float mScale = baseScale * scaleTries[si];
                        float midH = midHouse.size.y * mScale;
                        float midR = rawDiagR * mScale;
                        float midBaseY = midY - midH * 0.84f;
                        float midTopY  = midBaseY + midH;
                        float reqGap = (si == 0) ? 7.5f : 5.5f;

                        for (int li = 0; li < lateralOffsets.Length && !placedBuilding; li++)
                        {
                            Vector3 candXZ = baseMidXZ + perpXZ * lateralOffsets[li];
                            if (HasClearanceFromAll(candXZ, midR, midBaseY, midTopY, reqGap))
                            {
                                float yaw = (float)(rng.NextDouble() * 360.0);
                                Vector3 placeP = new Vector3(candXZ.x, midBaseY - midHouse.minY * mScale, candXZ.z);
                                PlacePrefab(midHouse.prefab, placeP, Quaternion.Euler(0f, yaw, 0f), Vector3.one * mScale, GetChunk(midY));
                                placedVolumes.Add(new PlacedVolume
                                {
                                    tag = "MidpointHouse",
                                    center = new Vector3(candXZ.x, midBaseY, candXZ.z),
                                    radius = midR,
                                    minY = midBaseY,
                                    maxY = midTopY
                                });
                                totalInsertedHouses++;

                                float subGap = Vector3.Distance(new Vector3(prevTop.x, 0f, prevTop.z), candXZ) - (prevR + midR);
                                if (subGap > maxNormalEdgeGap) maxNormalEdgeGap = subGap;
                                prevTop = new Vector3(candXZ.x, midY, candXZ.z);
                                prevPeakY = midTopY;
                                prevR = midR;
                                placedBuilding = true;
                            }
                        }
                    }

                    if (!placedBuilding && pBounce != null)
                    {
                        // Last-resort fallback only if every building position/scale was blocked
                        Vector3 toNext = new Vector3(toTop.x - prevTop.x, 0f, toTop.z - prevTop.z);
                        float hDist = toNext.magnitude;
                        float padY = Mathf.Max(prevTop.y, prevPeakY) + 0.08f;
                        float dy = Mathf.Max(1.0f, toTop.y - padY);
                        Quaternion padRot = toNext.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toNext.normalized, Vector3.up) : Quaternion.identity;
                        var bpGo = PlacePrefab(pBounce, new Vector3(prevTop.x, padY, prevTop.z), padRot, Vector3.one, GetChunk(padY));
                        var bp = bpGo.GetComponent<BouncePad>();
                        if (bp != null)
                        {
                            const float g = 19.0f;
                            const float apexMargin = 6.5f;
                            float vy = Mathf.Sqrt(2f * g * (dy + apexMargin));
                            float ft = (vy / g) + Mathf.Sqrt(2f * apexMargin / g);
                            bp.launchSpeed = vy;
                            bp.forwardLaunchSpeed = Mathf.Clamp((hDist / Mathf.Max(0.8f, ft)) * 0.90f, 10.0f, 28.0f);
                        }
                        totalGimmicks++;
                        return;
                    }
                }

                float lastGap = Vector3.Distance(new Vector3(prevTop.x, 0f, prevTop.z), toXZ) - (prevR + toR);
                if (lastGap > maxNormalEdgeGap) maxNormalEdgeGap = lastGap;
            }

            // Main climb loop: BUILDING-FIRST parkour (6-9 consecutive buildings per cluster, rare BouncePads & platforms)
            // EVERY single object registered & verified for clear air gap!
            while (curTop.y < SummitAltitude - 14f)
            {
                clusterIndex++;
                int zone = Mathf.Clamp(Mathf.FloorToInt(curTop.y / 400f), 0, 4);

                // Huge sweeping grand spiral radius: 225m..335m so extra-wide spacing has massive open sky between turns
                float targetRadius = 280f + 55f * Mathf.Sin(curTop.y * 0.003f);

                // --- A. BUILDING-TO-BUILDING PARKOUR CLUSTER (6 to 9 consecutive climbable buildings) ---
                int housesInCluster = rng.Next(6, 10);
                for (int h = 0; h < housesInCluster && curTop.y < SummitAltitude - 18f; h++)
                {
                    HouseAssetInfo house = NextHouse();

                    // Rare scenic BouncePad vaults (15% at end of cluster) — prioritize continuous building-to-building climbing!
                    bool useBounceVault = (totalClimbHouses >= 4 && h == housesInCluster - 1 && pBounce != null && rng.NextDouble() < 0.15 && curTop.y < SummitAltitude - 32f);

                    float buildingH = useBounceVault
                        ? Mathf.Lerp(10.5f, 14.5f, (float)rng.NextDouble())
                        : Mathf.Lerp(6.5f, 9.5f, (float)rng.NextDouble());

                    float scale = buildingH / Mathf.Max(0.25f, house.size.y);
                    float w = house.size.x * scale;
                    float d = house.size.z * scale;
                    float footR = 0.5f * Mathf.Sqrt(w * w + d * d);

                    float stepRise;
                    float edgeGap;
                    if (useBounceVault)
                    {
                        // BouncePad sections are pulled MUCH FARTHER apart (52m..68m sky gap + 20m..28m vertical climb!)
                        stepRise = Mathf.Lerp(20.0f, 28.0f, (float)rng.NextDouble());
                        edgeGap  = Mathf.Lerp(52.0f, 68.0f, (float)rng.NextDouble());
                    }
                    else
                    {
                        stepRise = Mathf.Lerp(1.60f, 2.30f, (float)rng.NextDouble());
                        edgeGap  = Mathf.Lerp(MinObjectGap + 0.50f, MinObjectGap + 5.50f, (float)rng.NextDouble());
                    }

                    float nextWalkableTopY = curTop.y + stepRise;
                    float houseBaseY = nextWalkableTopY - buildingH * 0.84f;
                    float houseTopY = houseBaseY + buildingH;
                    float centerDist = curRadius + footR + edgeGap;

                    Vector3 baseDir = ComputeWideSpiralDir(curTop, ref spiralAngle, targetRadius, useBounceVault ? 0.24f : 0.16f, rng);
                    Vector3 nextCenterXZ = ResolveClearPosition(
                        new Vector3(curTop.x, 0f, curTop.z),
                        baseDir,
                        centerDist,
                        footR,
                        houseBaseY,
                        houseTopY,
                        MinObjectGap,
                        out _
                    );

                    if (useBounceVault)
                    {
                        // Mount BouncePad cleanly ON TOP of the host house's TRUE roof peak (NEVER buried inside a pitched roof!)
                        float padY = Mathf.Max(curTop.y, curRoofPeakY) + 0.08f;
                        Vector3 padPos = new Vector3(curTop.x, padY, curTop.z);
                        Vector3 toTargetFlat = new Vector3(nextCenterXZ.x - padPos.x, 0f, nextCenterXZ.z - padPos.z);
                        float horizDist = toTargetFlat.magnitude;
                        Quaternion padRot = toTargetFlat.sqrMagnitude > 0.01f
                            ? Quaternion.LookRotation(toTargetFlat.normalized, Vector3.up)
                            : Quaternion.identity;

                        var bpGo = PlacePrefab(pBounce, padPos, padRot, Vector3.one, GetChunk(padPos.y));
                        var bp = bpGo.GetComponent<BouncePad>();
                        if (bp != null)
                        {
                            // Exact ballistic arc (g = 19.0) from true rooftop padY to target roof
                            const float g = 19.0f;
                            const float apexMargin = 8.5f;
                            float actualRise = Mathf.Max(2.0f, nextWalkableTopY - padY);
                            float vy = Mathf.Sqrt(2f * g * (actualRise + apexMargin));
                            float flightTime = (vy / g) + Mathf.Sqrt(2f * apexMargin / g);
                            bp.launchSpeed = vy;
                            bp.forwardLaunchSpeed = Mathf.Clamp((horizDist / Mathf.Max(1.0f, flightTime)) * 0.92f, 18.0f, 44.0f);
                        }
                        totalGimmicks++;
                    }

                    float yaw = (float)(rng.NextDouble() * 360.0);
                    float subtleTilt = zone >= 3 ? (float)(rng.NextDouble() * 4.0 - 2.0) : 0f;
                    Quaternion houseRot = Quaternion.Euler(subtleTilt, yaw, 0f);

                    // ~28% of non-BouncePad building steps become a MERGED TWIN BUILDING (two different houses fused together!)
                    bool makeMergedPair = (!useBounceVault && totalClimbHouses >= 1 && rng.NextDouble() < 0.28);
                    if (makeMergedPair)
                    {
                        HouseAssetInfo houseB = NextHouse();
                        float buildingHB = Mathf.Lerp(6.8f, 10.2f, (float)rng.NextDouble());
                        float scaleB = buildingHB / Mathf.Max(0.25f, houseB.size.y);
                        float wB = houseB.size.x * scaleB;
                        float dB = houseB.size.z * scaleB;
                        float footRB = 0.5f * Mathf.Sqrt(wB * wB + dB * dB);

                        // Interlock House B directly into House A along a side-forward angle, stepped slightly higher so you climb A -> B!
                        float mergeAngle = (float)(rng.NextDouble() < 0.5 ? 1.0 : -1.0) * Mathf.Lerp(20f, 52f, (float)rng.NextDouble());
                        Vector3 mergeDir = (Quaternion.Euler(0f, mergeAngle, 0f) * baseDir).normalized;
                        float mergeOffset = (footR + footRB) * Mathf.Lerp(0.50f, 0.65f, (float)rng.NextDouble());

                        float stepWithinPair = Mathf.Lerp(1.15f, 1.85f, (float)rng.NextDouble());
                        float walkableTopYB = nextWalkableTopY + stepWithinPair;
                        float houseBaseYB = walkableTopYB - buildingHB * 0.84f;
                        float houseTopYB = houseBaseYB + buildingHB;

                        // Exact enclosing bounding circle of the fused A+B compound so it stays MinObjectGap clear of all OTHER objects
                        float compoundR = 0.5f * (mergeOffset + footR + footRB);
                        float compoundMinY = Mathf.Min(houseBaseY, houseBaseYB);
                        float compoundMaxY = Mathf.Max(houseTopY, houseTopYB);

                        Vector3 houseBXZ = nextCenterXZ + mergeDir * mergeOffset;
                        Vector3 compoundCenterXZ = nextCenterXZ + mergeDir * (0.5f * (mergeOffset + footRB - footR));

                        if (HasClearanceFromAll(compoundCenterXZ, compoundR, compoundMinY, compoundMaxY, MinObjectGap))
                        {
                            // Place House A
                            Vector3 placePosA = new Vector3(nextCenterXZ.x, houseBaseY - house.minY * scale, nextCenterXZ.z);
                            PlacePrefab(house.prefab, placePosA, houseRot, Vector3.one * scale, GetChunk(nextWalkableTopY));

                            // Place merged House B fused into House A
                            float yawB = (float)(rng.NextDouble() * 360.0);
                            float tiltB = (float)(rng.NextDouble() * 5.0 - 2.5);
                            Vector3 placePosB = new Vector3(houseBXZ.x, houseBaseYB - houseB.minY * scaleB, houseBXZ.z);
                            PlacePrefab(houseB.prefab, placePosB, Quaternion.Euler(tiltB, yawB, 0f), Vector3.one * scaleB, GetChunk(walkableTopYB));

                            // Register single enclosing volume for the merged twin compound
                            placedVolumes.Add(new PlacedVolume
                            {
                                tag = "MergedHousePair",
                                center = new Vector3(compoundCenterXZ.x, compoundMinY, compoundCenterXZ.z),
                                radius = compoundR,
                                minY = compoundMinY,
                                maxY = compoundMaxY
                            });

                            totalClimbHouses += 2;
                            totalMergedPairs++;

                            Vector3 newTopA = new Vector3(nextCenterXZ.x, nextWalkableTopY, nextCenterXZ.z);
                            BridgeLargeGapWithBuildings(curTop, curRadius, newTopA, footR);

                            // Advance climb cursor to the higher roof of the merged pair (House B)
                            curTop = new Vector3(houseBXZ.x, walkableTopYB, houseBXZ.z);
                            curRoofPeakY = houseTopYB;
                            curRadius = footRB;
                            continue;
                        }
                    }

                    Vector3 placePos = new Vector3(nextCenterXZ.x, houseBaseY - house.minY * scale, nextCenterXZ.z);
                    PlacePrefab(house.prefab, placePos, houseRot, Vector3.one * scale, GetChunk(nextWalkableTopY));
                    placedVolumes.Add(new PlacedVolume
                    {
                        tag = "House",
                        center = new Vector3(nextCenterXZ.x, houseBaseY, nextCenterXZ.z),
                        radius = footR,
                        minY = houseBaseY,
                        maxY = houseTopY
                    });
                    totalClimbHouses++;

                    Vector3 newTop = new Vector3(nextCenterXZ.x, nextWalkableTopY, nextCenterXZ.z);
                    if (!useBounceVault)
                    {
                        BridgeLargeGapWithBuildings(curTop, curRadius, newTop, footR);
                    }
                    curTop = newTop;
                    curRoofPeakY = houseTopY;
                    curRadius = footR;
                }

                if (curTop.y >= SummitAltitude - 14f) break;

                // --- B. OCCASIONAL BIG PLATFORM / SLANTED RAMP / GIMMICK ACCENT ---
                int bridgeCount = (rng.NextDouble() < 0.58) ? 1 : 0;
                for (int b = 0; b < bridgeCount && curTop.y < SummitAltitude - 14f; b++)
                {
                    Vector3 baseHopDir = ComputeWideSpiralDir(curTop, ref spiralAngle, targetRadius, 0.11f, rng);
                    double roll = rng.NextDouble();

                    // ~48% of bridge accents are SLANTED / TILTED PLATFORMS (upward climbing ramps or diagonal banked slabs!)
                    if (roll < 0.48 && pPlatform != null)
                    {
                        bool isUpwardRamp = rng.NextDouble() < 0.65;
                        float tiltDeg = isUpwardRamp
                            ? Mathf.Lerp(17f, 25f, (float)rng.NextDouble())
                            : Mathf.Lerp(11f, 17f, (float)rng.NextDouble());
                        float bankDeg = isUpwardRamp
                            ? (float)(rng.NextDouble() * 8.0 - 4.0)
                            : (rng.NextDouble() < 0.5 ? 1f : -1f) * Mathf.Lerp(14f, 22f, (float)rng.NextDouble());

                        float scaleX = BigPlatformScaleXZ;                 // 10m wide
                        float scaleZ = isUpwardRamp ? 3.25f : BigPlatformScaleXZ; // 13m long ramp or 10m banked slab
                        float halfLen = 2.0f * scaleZ;                     // 6.5m or 5.0m
                        float horizHalfLen = halfLen * Mathf.Cos(tiltDeg * Mathf.Deg2Rad);
                        float vertHalfRise = halfLen * Mathf.Sin(tiltDeg * Mathf.Deg2Rad);
                        float platR = Mathf.Sqrt((2.0f * scaleX) * (2.0f * scaleX) + horizHalfLen * horizHalfLen);

                        float edgeGap = Mathf.Lerp(MinObjectGap + 0.25f, MinObjectGap + 1.4f, (float)rng.NextDouble());
                        float entryY = curTop.y + 1.15f;
                        float centerY = entryY + vertHalfRise;
                        float exitY = centerY + vertHalfRise;

                        Vector3 centerXZ = ResolveClearPosition(
                            new Vector3(curTop.x, 0f, curTop.z),
                            baseHopDir,
                            curRadius + platR + edgeGap,
                            platR,
                            entryY - 1.5f,
                            exitY + 1.5f,
                            MinObjectGap,
                            out Vector3 hopDir
                        );
                        Vector3 centerP = new Vector3(centerXZ.x, centerY, centerXZ.z);
                        // Negative X pitch tilts local +Z (forward along hopDir) UPWARD!
                        Quaternion slantRot = Quaternion.LookRotation(hopDir, Vector3.up) * Quaternion.Euler(-tiltDeg, 0f, bankDeg);
                        var slantGo = PlacePrefab(pPlatform, centerP, slantRot, new Vector3(scaleX, 1f, scaleZ), GetChunk(centerY));
                        slantGo.name = isUpwardRamp ? "SlantedRamp_Platform" : "BankedSlanted_Platform";

                        placedVolumes.Add(new PlacedVolume
                        {
                            tag = "SlantedPlatform",
                            center = centerP,
                            radius = platR,
                            minY = entryY - 1.5f,
                            maxY = exitY + 1.5f
                        });

                        Vector3 entryTop = new Vector3(centerP.x - hopDir.x * horizHalfLen, entryY, centerP.z - hopDir.z * horizHalfLen);
                        BridgeLargeGapWithBuildings(curTop, curRadius, entryTop, 1.5f);

                        // Advance climb cursor to the high exit edge of the slanted platform!
                        curTop = new Vector3(centerP.x + hopDir.x * horizHalfLen, exitY + 0.15f, centerP.z + hopDir.z * horizHalfLen);
                        curRoofPeakY = exitY + 0.15f;
                        curRadius = 2.0f;
                        totalPlatforms++;
                        totalSlantedPlatforms++;
                        continue;
                    }

                    if (zone >= 1 && roll < 0.64 && pMoving != null)
                    {
                        // Big Moving Platform (10m x 10m) — verify FULL sweep path stays clear of every object!
                        float platR = BigPlatformCornerR;
                        float edgeGap = Mathf.Lerp(MinObjectGap + 0.15f, MinObjectGap + 0.9f, (float)rng.NextDouble());
                        float startY = curTop.y + 1.4f;
                        Vector3 startXZ = ResolveClearPosition(
                            new Vector3(curTop.x, 0f, curTop.z),
                            baseHopDir,
                            curRadius + platR + edgeGap,
                            platR,
                            startY - 0.5f,
                            startY + 1.0f,
                            MinObjectGap,
                            out Vector3 hopDir
                        );
                        Vector3 startP = new Vector3(startXZ.x, startY, startXZ.z);
                        Vector3 travel = hopDir * Mathf.Lerp(7.5f, 11.5f, (float)rng.NextDouble())
                                       + Vector3.up * Mathf.Lerp(2.8f, 5.2f, (float)rng.NextDouble());

                        if (HasSweepClearance(startP, travel, platR, 0.5f, 1.0f, MinObjectGap))
                        {
                            var mGo = PlacePrefab(
                                pMoving,
                                startP,
                                Quaternion.LookRotation(hopDir, Vector3.up),
                                new Vector3(BigPlatformScaleXZ, 1f, BigPlatformScaleXZ),
                                GetChunk(startP.y)
                            );
                            var mp = mGo.GetComponent<MovingPlatform>();
                            if (mp != null)
                            {
                                mp.moveOffset = travel;
                                mp.cycleSeconds = Mathf.Clamp(6.2f - zone * 0.35f, 4.2f, 6.2f);
                                mp.phaseOffset = (float)rng.NextDouble();
                            }
                            // Register start, mid, and end sweep volumes so nothing later clips into the moving platform
                            for (int s = 0; s <= 2; s++)
                            {
                                Vector3 sp = startP + travel * (s * 0.5f);
                                placedVolumes.Add(new PlacedVolume
                                {
                                    tag = "MovingPlatform",
                                    center = sp,
                                    radius = platR,
                                    minY = sp.y - 0.5f,
                                    maxY = sp.y + 1.0f
                                });
                            }
                            BridgeLargeGapWithBuildings(curTop, curRadius, startP, platR);
                            curTop = startP + travel + Vector3.up * 0.2f;
                            curRoofPeakY = curTop.y;
                            curRadius = platR;
                            totalGimmicks++;
                            continue;
                        }
                    }

                    if (zone >= 2 && roll < 0.76 && pGear != null)
                    {
                        // Uniform Big Rotating Gear (~9.6m diameter, radius 4.8m)
                        const float gearScale = 3.2f;
                        const float gearR = 4.9f;
                        float edgeGap = Mathf.Lerp(MinObjectGap + 0.15f, MinObjectGap + 1.0f, (float)rng.NextDouble());
                        float nextY = curTop.y + 1.75f;
                        Vector3 nextXZ = ResolveClearPosition(
                            new Vector3(curTop.x, 0f, curTop.z),
                            baseHopDir,
                            curRadius + gearR + edgeGap,
                            gearR,
                            nextY - 0.5f,
                            nextY + 1.0f,
                            MinObjectGap,
                            out _
                        );
                        Vector3 nextP = new Vector3(nextXZ.x, nextY, nextXZ.z);
                        var gGo = PlacePrefab(pGear, nextP, Quaternion.identity, new Vector3(gearScale, 1.4f, gearScale), GetChunk(nextY));
                        var rp = gGo.GetComponent<RotatingPlatform>();
                        if (rp != null) rp.degreesPerSecond = (18f + zone * 5f) * (b % 2 == 0 ? 1f : -1f);
                        placedVolumes.Add(new PlacedVolume
                        {
                            tag = "RotatingGear",
                            center = nextP,
                            radius = gearR,
                            minY = nextY - 0.5f,
                            maxY = nextY + 1.0f
                        });
                        BridgeLargeGapWithBuildings(curTop, curRadius, nextP + Vector3.up * 0.45f, gearR);
                        curTop = nextP + Vector3.up * 0.45f;
                        curRoofPeakY = curTop.y;
                        curRadius = gearR;
                        totalGimmicks++;
                    }
                    else if (roll < 0.86 && pContainer != null)
                    {
                        // Uniform Big Shipping Container Deck (~10m x 7.7m, corner radius 6.3m)
                        const float contR = 6.35f;
                        float edgeGap = Mathf.Lerp(MinObjectGap + 0.15f, MinObjectGap + 1.0f, (float)rng.NextDouble());
                        float topY = curTop.y + 1.7f;
                        Vector3 topXZ = ResolveClearPosition(
                            new Vector3(curTop.x, 0f, curTop.z),
                            baseHopDir,
                            curRadius + contR + edgeGap,
                            contR,
                            topY - 2.6f,
                            topY + 0.5f,
                            MinObjectGap,
                            out Vector3 hopDir
                        );
                        Vector3 topP = new Vector3(topXZ.x, topY, topXZ.z);
                        Quaternion rot = Quaternion.LookRotation(hopDir, Vector3.up) * Quaternion.Euler(0f, 90f, 0f);
                        PlacePrefab(pContainer, topP - Vector3.up * 2.55f, rot, new Vector3(1.65f, 1.0f, 3.2f), GetChunk(topY));
                        placedVolumes.Add(new PlacedVolume
                        {
                            tag = "Container",
                            center = topP,
                            radius = contR,
                            minY = topY - 2.6f,
                            maxY = topY + 0.5f
                        });
                        BridgeLargeGapWithBuildings(curTop, curRadius, topP, contR);
                        curTop = topP;
                        curRoofPeakY = curTop.y;
                        curRadius = contR;
                        totalPlatforms++;
                    }
                    else if (zone >= 2 && roll < 0.92 && pPipe != null)
                    {
                        // Wide Big Pipe Deck (~10m x 4m, corner radius 5.4m)
                        const float pipeR = 5.4f;
                        float edgeGap = Mathf.Lerp(MinObjectGap + 0.15f, MinObjectGap + 0.9f, (float)rng.NextDouble());
                        float topY = curTop.y + 1.65f;
                        Vector3 topXZ = ResolveClearPosition(
                            new Vector3(curTop.x, 0f, curTop.z),
                            baseHopDir,
                            curRadius + pipeR + edgeGap,
                            pipeR,
                            topY - 1.2f,
                            topY + 0.5f,
                            MinObjectGap,
                            out Vector3 hopDir
                        );
                        Vector3 topP = new Vector3(topXZ.x, topY, topXZ.z);
                        Quaternion rot = Quaternion.LookRotation(hopDir, Vector3.up) * Quaternion.Euler(0f, 90f, 0f);
                        PlacePrefab(pPipe, topP - Vector3.up * 1.1f, rot, new Vector3(2.5f, 2.0f, 6.0f), GetChunk(topY));
                        placedVolumes.Add(new PlacedVolume
                        {
                            tag = "PipeDeck",
                            center = topP,
                            radius = pipeR,
                            minY = topY - 1.2f,
                            maxY = topY + 0.5f
                        });
                        BridgeLargeGapWithBuildings(curTop, curRadius, topP, pipeR);
                        curTop = topP;
                        curRoofPeakY = curTop.y;
                        curRadius = pipeR;
                        totalPlatforms++;
                    }
                    else if (roll < 0.96 && pBeam != null)
                    {
                        // Wide Big Steel Girder Deck (~10m x 4.5m, corner radius 5.5m)
                        const float beamR = 5.5f;
                        float edgeGap = Mathf.Lerp(MinObjectGap + 0.15f, MinObjectGap + 0.9f, (float)rng.NextDouble());
                        float topY = curTop.y + 1.65f;
                        Vector3 topXZ = ResolveClearPosition(
                            new Vector3(curTop.x, 0f, curTop.z),
                            baseHopDir,
                            curRadius + beamR + edgeGap,
                            beamR,
                            topY - 0.9f,
                            topY + 0.5f,
                            MinObjectGap,
                            out Vector3 hopDir
                        );
                        Vector3 topP = new Vector3(topXZ.x, topY, topXZ.z);
                        Quaternion rot = Quaternion.LookRotation(hopDir, Vector3.up) * Quaternion.Euler(0f, 90f, 0f);
                        PlacePrefab(pBeam, topP - Vector3.up * 0.76f, rot, new Vector3(2.5f, 2.0f, 10.0f), GetChunk(topY));
                        placedVolumes.Add(new PlacedVolume
                        {
                            tag = "BeamDeck",
                            center = topP,
                            radius = beamR,
                            minY = topY - 0.9f,
                            maxY = topY + 0.5f
                        });
                        BridgeLargeGapWithBuildings(curTop, curRadius, topP, beamR);
                        curTop = topP;
                        curRoofPeakY = curTop.y;
                        curRadius = beamR;
                        totalPlatforms++;
                    }
                    else
                    {
                        // Uniform Big 10m x 10m Platform
                        float platR = BigPlatformCornerR;
                        float edgeGap = Mathf.Lerp(MinObjectGap + 0.15f, MinObjectGap + 1.0f, (float)rng.NextDouble());
                        float nextY = curTop.y + 1.75f;
                        Vector3 nextXZ = ResolveClearPosition(
                            new Vector3(curTop.x, 0f, curTop.z),
                            baseHopDir,
                            curRadius + platR + edgeGap,
                            platR,
                            nextY - 0.5f,
                            nextY + 0.5f,
                            MinObjectGap,
                            out Vector3 hopDir
                        );
                        Vector3 nextP = new Vector3(nextXZ.x, nextY, nextXZ.z);
                        PlacePrefab(pPlatform, nextP, Quaternion.LookRotation(hopDir, Vector3.up), new Vector3(BigPlatformScaleXZ, 1f, BigPlatformScaleXZ), GetChunk(nextY));
                        placedVolumes.Add(new PlacedVolume
                        {
                            tag = "Platform",
                            center = nextP,
                            radius = platR,
                            minY = nextY - 0.5f,
                            maxY = nextY + 0.5f
                        });
                        BridgeLargeGapWithBuildings(curTop, curRadius, nextP + Vector3.up * 0.2f, platR);
                        curTop = nextP + Vector3.up * 0.2f;
                        curRoofPeakY = curTop.y;
                        curRadius = platR;
                        totalPlatforms++;
                    }
                }
            }

            // Final approach road climbing up to Y = 2000m Colosseum:
            // Mostly iconic BUILDINGS from the 32-house set (interspersed with occasional platforms), leading onto the final approach bridge!
            Vector3 summitDir = new Vector3(Mathf.Cos(spiralAngle), 0f, Mathf.Sin(spiralAngle)).normalized;
            int finalStepIdx = 0;
            while (curTop.y < SummitAltitude - 1.8f)
            {
                finalStepIdx++;
                float rem = SummitAltitude - curTop.y;
                float dy = Mathf.Min(1.80f, rem);
                float nextY = curTop.y + dy;

                // Use buildings for ~85% of the final approach road (every 6th step is a big platform for variety)
                bool placeHouseOnFinalRoad = (finalStepIdx % 6 != 0);
                if (placeHouseOnFinalRoad)
                {
                    HouseAssetInfo fHouse = NextHouse();
                    float fH = Mathf.Lerp(7.0f, 9.8f, (float)rng.NextDouble());
                    float fScale = fH / Mathf.Max(0.25f, fHouse.size.y);
                    float fw = fHouse.size.x * fScale;
                    float fd = fHouse.size.z * fScale;
                    float fFootR = 0.5f * Mathf.Sqrt(fw * fw + fd * fd);

                    float fBaseY = nextY - fH * 0.84f;
                    float fTopY = fBaseY + fH;
                    Vector3 nextXZ = ResolveClearPosition(
                        new Vector3(curTop.x, 0f, curTop.z),
                        summitDir,
                        curRadius + fFootR + MinObjectGap + 0.6f,
                        fFootR,
                        fBaseY,
                        fTopY,
                        MinObjectGap,
                        out summitDir
                    );
                    float yaw = (float)(rng.NextDouble() * 360.0);
                    Vector3 placeP = new Vector3(nextXZ.x, fBaseY - fHouse.minY * fScale, nextXZ.z);
                    PlacePrefab(fHouse.prefab, placeP, Quaternion.Euler(0f, yaw, 0f), Vector3.one * fScale, GetChunk(nextY));
                    placedVolumes.Add(new PlacedVolume
                    {
                        tag = "FinalApproachHouse",
                        center = new Vector3(nextXZ.x, fBaseY, nextXZ.z),
                        radius = fFootR,
                        minY = fBaseY,
                        maxY = fTopY
                    });
                    Vector3 newTop = new Vector3(nextXZ.x, nextY, nextXZ.z);
                    BridgeLargeGapWithBuildings(curTop, curRadius, newTop, fFootR);
                    curTop = newTop;
                    curRoofPeakY = fTopY;
                    curRadius = fFootR;
                    totalClimbHouses++;
                }
                else
                {
                    Vector3 nextXZ = ResolveClearPosition(
                        new Vector3(curTop.x, 0f, curTop.z),
                        summitDir,
                        curRadius + BigPlatformCornerR + MinObjectGap + 0.5f,
                        BigPlatformCornerR,
                        nextY - 0.5f,
                        nextY + 0.5f,
                        MinObjectGap,
                        out summitDir
                    );
                    Vector3 nextP = new Vector3(nextXZ.x, nextY, nextXZ.z);
                    // Tilt occasional platforms on the final approach road too (gentle upward ramp!)
                    bool slantFinal = (rng.NextDouble() < 0.55);
                    float fTilt = slantFinal ? 16f : 0f;
                    float fBank = slantFinal ? (rng.NextDouble() < 0.5 ? 10f : -10f) : 0f;
                    Quaternion fPlatRot = Quaternion.LookRotation(summitDir, Vector3.up) * Quaternion.Euler(-fTilt, 0f, fBank);
                    PlacePrefab(pPlatform, nextP, fPlatRot, new Vector3(BigPlatformScaleXZ, 1f, BigPlatformScaleXZ), GetChunk(nextY));
                    if (slantFinal) totalSlantedPlatforms++;
                    placedVolumes.Add(new PlacedVolume
                    {
                        tag = slantFinal ? "SlantedFinalPlatform" : "FinalPlatform",
                        center = nextP,
                        radius = BigPlatformCornerR,
                        minY = nextY - 1.2f,
                        maxY = nextY + 1.5f
                    });
                    BridgeLargeGapWithBuildings(curTop, curRadius, nextP + Vector3.up * 0.2f, BigPlatformCornerR);
                    curTop = nextP + Vector3.up * (slantFinal ? 1.1f : 0.2f);
                    curRoofPeakY = curTop.y;
                    curRadius = BigPlatformCornerR;
                    totalPlatforms++;
                }
            }

            // Place Approach Bridge + Elevated 1680m Colosseum with extra-wide jump gaps from the last building AND from each other!
            // Layout along summitDir: [curTop] --(18.0m gap)--> [ApproachBridge (10x10, R=7.07)] --(18.5m gap)--> [Colosseum (R=840, sits HIGHER!)]
            float bridgeCenterOffset = curRadius + BigPlatformCornerR + MinObjectGap + 2.0f;
            float arenaCenterOffset  = bridgeCenterOffset + BigPlatformCornerR + 18.5f + ColosseumRadius;
            float approachPlatformY  = curTop.y;

            Vector3 summitCenterXZ = new Vector3(curTop.x, 0f, curTop.z) + summitDir * arenaCenterOffset;
            Vector3 summitPos = new Vector3(summitCenterXZ.x, approachPlatformY, summitCenterXZ.z);

            var summitGo = PlacePrefab(pSummit, summitPos, Quaternion.identity, Vector3.one, chunkRoots[ChunkCount - 1]);
            GameObject arenaPrefab = EnsureSummitArenaPrefab();
            if (arenaPrefab != null)
            {
                PlaceArenaAtSummit(arenaPrefab, summitGo.transform, -summitDir, approachPlatformY, chunkRoots[ChunkCount - 1]);
                Vector3 bridgePos = new Vector3(curTop.x, approachPlatformY, curTop.z) + summitDir * bridgeCenterOffset;
                placedVolumes.Add(new PlacedVolume
                {
                    tag = "SummitApproachBridge",
                    center = bridgePos,
                    radius = BigPlatformCornerR,
                    minY = approachPlatformY - 0.5f,
                    maxY = approachPlatformY + 0.5f
                });
                placedVolumes.Add(new PlacedVolume
                {
                    tag = "SummitColosseum",
                    center = summitPos,
                    radius = ColosseumRadius,
                    minY = approachPlatformY + 1.6f,
                    maxY = approachPlatformY + 1.6f + 480f
                });
            }

            // Verify zero overlaps across ALL placed objects (buildings + platforms + gears + plaza + summit)
            float minClearance = float.MaxValue;
            int overlapPairs = 0;
            for (int i = 0; i < placedVolumes.Count; i++)
            {
                for (int j = i + 1; j < placedVolumes.Count; j++)
                {
                    var a = placedVolumes[i];
                    var b = placedVolumes[j];
                    // Skip self-sweep segments of the same MovingPlatform
                    if (a.tag == "MovingPlatform" && b.tag == "MovingPlatform" && Mathf.Abs(i - j) <= 2) continue;
                    if (a.maxY + 1.0f < b.minY || a.minY - 1.0f > b.maxY) continue;
                    float d = Mathf.Sqrt((a.center.x - b.center.x) * (a.center.x - b.center.x) + (a.center.z - b.center.z) * (a.center.z - b.center.z));
                    float gap = d - (a.radius + b.radius);
                    if (gap < minClearance) minClearance = gap;
                    if (gap < 0f) overlapPairs++;
                }
            }

            // Scene Systems Manager
            var managerGo = new GameObject("OnlyUp_Manager");
            var streamer = managerGo.AddComponent<HeightChunkStreamer>();
            streamer.player = playerGo.transform;
            streamer.keepActiveBelow = 360f;
            streamer.keepActiveAbove = 450f;
            streamer.chunks = chunkEntries;

            var atmos = managerGo.AddComponent<AltitudeAtmosphereController>();
            atmos.player = playerGo.transform;
            atmos.mainCamera = cam;
            atmos.directionalLight = dirLight;
            atmos.summitHeight = SummitAltitude;

            var hud = managerGo.AddComponent<OnlyUpHUD>();
            hud.checkpointSystem = playerGo.GetComponent<PlayerCheckpointSystem>();
            hud.summitHeight = SummitAltitude;

            new GameObject("User_Checkpoints");

            Directory.CreateDirectory("Assets/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);

            Debug.Log($"[OnlyUpGenerator] Built {ScenePath}! Climbable Houses: {totalClimbHouses} (Merged Twin Pairs: {totalMergedPairs}) | Auto-Inserted Midpoint Houses: {totalInsertedHouses} | Big Platforms: {totalPlatforms} (Slanted: {totalSlantedPlatforms}) | Gimmicks: {totalGimmicks} | Max Normal Gap (no BouncePad): {maxNormalEdgeGap:F2}m | All-Object Min Clearance: {minClearance:F2}m (Overlaps: {overlapPairs})");
        }

        private static Vector3 ComputeWideSpiralDir(Vector3 curPos, ref float spiralAngle, float targetRadius, float angleStep, System.Random rng)
        {
            spiralAngle += angleStep + (float)(rng.NextDouble() * 0.06);
            Vector3 tangent = new Vector3(Mathf.Cos(spiralAngle), 0f, Mathf.Sin(spiralAngle)).normalized;

            Vector3 flat = new Vector3(curPos.x, 0f, curPos.z);
            float dist = flat.magnitude;
            if (dist > 1f)
            {
                Vector3 radial = flat / dist;
                if (dist > targetRadius + 16f)
                    tangent = (tangent - radial * 0.55f).normalized;
                else if (dist < targetRadius - 16f)
                    tangent = (tangent + radial * 0.55f).normalized;
            }
            return tangent;
        }

        private static void EnsureHouseMeshColliders()
        {
            if (!Directory.Exists(HousePrefabDir)) return;

            string[] files = Directory.GetFiles(HousePrefabDir, "*.prefab");
            int updated = 0;
            foreach (string path in files)
            {
                string unityPath = path.Replace("\\", "/");
                GameObject root = PrefabUtility.LoadPrefabContents(unityPath);
                if (root == null) continue;

                bool changed = false;
                foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>())
                {
                    if (mf.sharedMesh == null) continue;
                    bool hasCorrectMeshCol = false;
                    foreach (Collider col in mf.gameObject.GetComponents<Collider>())
                    {
                        if (col is MeshCollider mc && mc.sharedMesh == mf.sharedMesh && !mc.convex)
                        {
                            hasCorrectMeshCol = true;
                        }
                        else
                        {
                            Object.DestroyImmediate(col);
                            changed = true;
                        }
                    }
                    if (!hasCorrectMeshCol)
                    {
                        var mc = mf.gameObject.AddComponent<MeshCollider>();
                        mc.sharedMesh = mf.sharedMesh;
                        mc.convex = false;
                        changed = true;
                    }
                }

                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, unityPath);
                    updated++;
                }
                PrefabUtility.UnloadPrefabContents(root);
            }

            if (updated > 0)
            {
                AssetDatabase.SaveAssets();
                Debug.Log($"[OnlyUpGenerator] Upgraded {updated} house prefabs to exact MeshCollider for building parkour.");
            }
        }

        private static void BuildStartingPlaza(Transform parent, GameObject checkpointPrefab)
        {
            var plaza = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            plaza.name = "StartingPlaza_0m";
            plaza.transform.SetParent(parent, false);
            plaza.transform.position = new Vector3(0f, -1.0f, 0f);
            plaza.transform.localScale = new Vector3(26f, 1.0f, 26f);
            var cap = plaza.GetComponent<Collider>();
            if (cap != null) Object.DestroyImmediate(cap);
            var mc = plaza.AddComponent<MeshCollider>();
            mc.sharedMesh = plaza.GetComponent<MeshFilter>().sharedMesh;
            mc.convex = true;
            Material matPlaza = AssetDatabase.LoadAssetAtPath<Material>($"{GameplayMatDir}/Mat_StartPlaza.mat");
            if (matPlaza != null) plaza.GetComponent<Renderer>().sharedMaterial = matPlaza;

            if (checkpointPrefab != null)
            {
                var cpGo = PlacePrefab(checkpointPrefab, new Vector3(5.5f, 0f, 4.5f), Quaternion.identity, Vector3.one, parent);
                cpGo.name = "CheckpointFlag_StartSample";
                var flag = cpGo.GetComponent<CheckpointFlag>();
                if (flag != null) flag.checkpointName = "起點廣場";
            }
        }

        private static List<HouseAssetInfo> LoadAndMeasureHouses()
        {
            var list = new List<HouseAssetInfo>();
            if (!Directory.Exists(HousePrefabDir)) return list;

            string[] files = Directory.GetFiles(HousePrefabDir, "*.prefab");
            System.Array.Sort(files);

            foreach (string path in files)
            {
                string unityPath = path.Replace("\\", "/");
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(unityPath);
                if (prefab == null) continue;

                var temp = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                temp.transform.position = Vector3.zero;
                temp.transform.localScale = Vector3.one;

                Bounds bounds = new Bounds(Vector3.zero, Vector3.zero);
                bool hasBounds = false;
                foreach (Renderer r in temp.GetComponentsInChildren<Renderer>())
                {
                    if (!hasBounds) { bounds = r.bounds; hasBounds = true; }
                    else bounds.Encapsulate(r.bounds);
                }

                if (!hasBounds)
                {
                    bounds = new Bounds(new Vector3(0f, 1f, 0f), Vector3.one * 2f);
                }

                list.Add(new HouseAssetInfo
                {
                    prefab = prefab,
                    size = bounds.size,
                    minY = bounds.min.y
                });

                Object.DestroyImmediate(temp);
            }
            return list;
        }

        private static GameObject PlacePrefab(GameObject prefab, Vector3 pos, Quaternion rot, Vector3 scale, Transform parent)
        {
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            inst.transform.SetPositionAndRotation(pos, rot * prefab.transform.localRotation);
            inst.transform.localScale = scale;
            return inst;
        }

        private static GameObject LoadPrefab(string path)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null) Debug.LogWarning($"[OnlyUpGenerator] Missing prefab at {path}");
            return go;
        }

        private static Material EnsureMat(string name, Color color, float smoothness)
        {
            string path = $"{GameplayMatDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            if (mat.HasProperty("_BaseColor"))  mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color"))      mat.SetColor("_Color", color);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void CreatePlayerRigPrefab(Material bodyMat, Material headMat, Material packMat, Material darkMat)
        {
            var root = new GameObject("PlayerRig");
            var cc = root.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.34f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.stepOffset = 0.48f;
            cc.slopeLimit = 55f;

            var ctrl = root.AddComponent<OnlyUpPlayerController>();
            root.AddComponent<PlayerCheckpointSystem>();

            var visual = new GameObject("VisualRoot");
            visual.transform.SetParent(root.transform, false);
            ctrl.visualRoot = visual.transform;

            AddPart(visual.transform, "Torso",    PrimitiveType.Capsule, new Vector3(0f, 1.05f, 0f),    new Vector3(0.50f, 0.42f, 0.36f), bodyMat);
            AddPart(visual.transform, "Head",     PrimitiveType.Sphere,  new Vector3(0f, 1.62f, 0f),    new Vector3(0.36f, 0.36f, 0.36f), headMat);
            AddPart(visual.transform, "Visor",    PrimitiveType.Cube,    new Vector3(0f, 1.64f, 0.16f), new Vector3(0.26f, 0.10f, 0.08f), darkMat);
            AddPart(visual.transform, "Backpack", PrimitiveType.Cube,    new Vector3(0f, 1.12f, -0.22f),new Vector3(0.32f, 0.42f, 0.18f), packMat);
            AddPart(visual.transform, "LegL",     PrimitiveType.Capsule, new Vector3(-0.14f, 0.40f, 0f),new Vector3(0.18f, 0.38f, 0.18f), darkMat);
            AddPart(visual.transform, "LegR",     PrimitiveType.Capsule, new Vector3(0.14f, 0.40f, 0f), new Vector3(0.18f, 0.38f, 0.18f), darkMat);
            AddPart(visual.transform, "ArmL",     PrimitiveType.Capsule, new Vector3(-0.34f, 1.08f, 0f),new Vector3(0.14f, 0.32f, 0.14f), bodyMat);
            AddPart(visual.transform, "ArmR",     PrimitiveType.Capsule, new Vector3(0.34f, 1.08f, 0f), new Vector3(0.14f, 0.32f, 0.14f), bodyMat);

            PrefabUtility.SaveAsPrefabAsset(root, $"{GameplayPrefabDir}/PlayerRig.prefab");
            Object.DestroyImmediate(root);
        }

        private static void CreateCheckpointPrefab(Material baseMat, Material beaconMat)
        {
            var root = new GameObject("CheckpointFlag");
            var trigger = root.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0f, 1.25f, 0f);
            trigger.size = new Vector3(2.4f, 2.5f, 2.4f);

            var cp = root.AddComponent<CheckpointFlag>();
            AddPart(root.transform, "Base", PrimitiveType.Cylinder, new Vector3(0f, 0.08f, 0f), new Vector3(1.4f, 0.08f, 1.4f), baseMat);
            AddPart(root.transform, "Pole", PrimitiveType.Cylinder, new Vector3(0f, 1.4f, 0f),  new Vector3(0.10f, 1.4f, 0.10f), baseMat);
            var flag = AddPart(root.transform, "Flag", PrimitiveType.Cube, new Vector3(0.55f, 2.35f, 0f), new Vector3(1.0f, 0.55f, 0.07f), beaconMat);
            cp.beaconRenderer = flag.GetComponent<Renderer>();

            PrefabUtility.SaveAsPrefabAsset(root, $"{GameplayPrefabDir}/CheckpointFlag.prefab");
            Object.DestroyImmediate(root);
        }

        private static void CreateBouncePadPrefab(Material baseMat, Material padMat)
        {
            var root = new GameObject("BouncePad");
            var pad = root.AddComponent<BouncePad>();

            var trigCol = root.AddComponent<BoxCollider>();
            trigCol.isTrigger = true;
            trigCol.center = new Vector3(0f, 0.48f, 0f);
            trigCol.size = new Vector3(2.8f, 0.78f, 2.8f);

            var frame = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            frame.name = "Frame";
            frame.transform.SetParent(root.transform, false);
            frame.transform.localPosition = new Vector3(0f, 0.10f, 0f);
            frame.transform.localScale = new Vector3(2.8f, 0.14f, 2.8f);
            var capCol = frame.GetComponent<Collider>();
            if (capCol != null) Object.DestroyImmediate(capCol);
            var frameMc = frame.AddComponent<MeshCollider>();
            frameMc.sharedMesh = frame.GetComponent<MeshFilter>().sharedMesh;
            frameMc.convex = true;
            if (baseMat != null) frame.GetComponent<Renderer>().sharedMaterial = baseMat;

            // Rooftop pedestal pillar extending downward so the BouncePad mounts cleanly on pitched roofs without floating
            AddPart(root.transform, "RooftopPedestal", PrimitiveType.Cylinder, new Vector3(0f, -0.95f, 0f), new Vector3(1.1f, 0.95f, 1.1f), baseMat);

            var disc = AddPart(root.transform, "SpringDisc", PrimitiveType.Cylinder, new Vector3(0f, 0.28f, 0f), new Vector3(2.4f, 0.10f, 2.4f), padMat);
            pad.visualDisc = disc.transform;

            // Bright directional chevron pointing along +Z (forward launch direction toward next distant building)
            Material arrowMat = EnsureMat("Mat_BounceArrow", new Color(1.0f, 0.94f, 0.25f), 0.7f);
            var arrowShaft = AddPart(disc.transform, "ArrowShaft", PrimitiveType.Cube, new Vector3(0f, 1.2f, -0.05f), new Vector3(0.14f, 0.35f, 0.48f), arrowMat);
            var arrowLeft  = AddPart(disc.transform, "ArrowLeft",  PrimitiveType.Cube, new Vector3(-0.14f, 1.2f, 0.16f), new Vector3(0.12f, 0.35f, 0.32f), arrowMat);
            var arrowRight = AddPart(disc.transform, "ArrowRight", PrimitiveType.Cube, new Vector3(0.14f, 1.2f, 0.16f),  new Vector3(0.12f, 0.35f, 0.32f), arrowMat);
            arrowLeft.transform.localRotation  = Quaternion.Euler(0f, 40f, 0f);
            arrowRight.transform.localRotation = Quaternion.Euler(0f, -40f, 0f);
            _ = arrowShaft;

            PrefabUtility.SaveAsPrefabAsset(root, $"{GameplayPrefabDir}/BouncePad.prefab");
            Object.DestroyImmediate(root);
        }

        private static void CreateMovingPlatformPrefab()
        {
            GameObject basePlat = LoadPrefab($"{ModularPrefabDir}/Mod_Platform_4x4.prefab");
            GameObject root = basePlat != null ? (GameObject)PrefabUtility.InstantiatePrefab(basePlat) : GameObject.CreatePrimitive(PrimitiveType.Cube);
            root.name = "MovingPlatform";
            if (root.GetComponent<MovingPlatform>() == null)
            {
                root.AddComponent<MovingPlatform>();
            }
            PrefabUtility.SaveAsPrefabAsset(root, $"{GameplayPrefabDir}/MovingPlatform.prefab");
            Object.DestroyImmediate(root);
        }

        private static void CreateRotatingGearPrefab()
        {
            GameObject baseGear = LoadPrefab($"{ModularPrefabDir}/Mod_Gear_3m.prefab");
            GameObject root = baseGear != null ? (GameObject)PrefabUtility.InstantiatePrefab(baseGear) : GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            root.name = "RotatingGear";
            if (root.GetComponent<RotatingPlatform>() == null)
            {
                root.AddComponent<RotatingPlatform>();
            }
            PrefabUtility.SaveAsPrefabAsset(root, $"{GameplayPrefabDir}/RotatingGear.prefab");
            Object.DestroyImmediate(root);
        }

        private static void CreateSummitBeaconPrefab(Material baseMat, Material goldMat)
        {
            var root = new GameObject("SummitBeacon");
            var goal = root.AddComponent<SummitGoal>();

            var deck = GameObject.CreatePrimitive(PrimitiveType.Cube);
            deck.name = "SummitDeck";
            deck.transform.SetParent(root.transform, false);
            deck.transform.localPosition = new Vector3(0f, -0.5f, 0f);
            deck.transform.localScale = new Vector3(12f, 1f, 12f);
            deck.GetComponent<Renderer>().sharedMaterial = baseMat;

            AddPart(root.transform, "Pillar", PrimitiveType.Cylinder, new Vector3(0f, 4f, 0f), new Vector3(0.6f, 4f, 0.6f), goldMat);
            var ring = AddPart(root.transform, "CrownRing", PrimitiveType.Cube, new Vector3(0f, 7.5f, 0f), new Vector3(4.5f, 0.45f, 4.5f), goldMat);
            goal.rotatingRing = ring.transform;

            var trig = root.AddComponent<BoxCollider>();
            trig.isTrigger = true;
            trig.center = new Vector3(0f, 2.5f, 0f);
            trig.size = new Vector3(10f, 5f, 10f);

            PrefabUtility.SaveAsPrefabAsset(root, $"{GameplayPrefabDir}/SummitBeacon.prefab");
            Object.DestroyImmediate(root);
        }

        private static GameObject AddPart(Transform parent, string name, PrimitiveType type, Vector3 localPos, Vector3 localScale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            var col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
            if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }
    }
}
