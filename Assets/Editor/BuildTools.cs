using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BuildTools
{
    private const string ModelDir       = "Assets/Models/Modular";
    private const string PrefabDir      = "Assets/Prefabs/Modular";
    private const string MatDir         = "Assets/Materials";
    private const string HouseModelDir  = "Assets/Models/Houses";
    private const string HousePrefabDir = "Assets/Prefabs/Houses";
    private const string HouseMatDir    = "Assets/Materials/Houses";

    public static void EnsureMaterials()
    {
        Directory.CreateDirectory(MatDir);
        CreateMatIfMissing("Mat_Wood",      new Color(0.55f, 0.37f, 0.22f));
        CreateMatIfMissing("Mat_Container", new Color(0.22f, 0.45f, 0.62f));
        CreateMatIfMissing("Mat_RustSteel", new Color(0.45f, 0.24f, 0.16f));
        CreateMatIfMissing("Mat_Gear",      new Color(0.68f, 0.56f, 0.28f));
        AssetDatabase.SaveAssets();
    }

    private static void CreateMatIfMissing(string name, Color color)
    {
        string path = $"{MatDir}/{name}.mat";
        if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return;
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        var mat = new Material(shader);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color"))     mat.SetColor("_Color", color);
        AssetDatabase.CreateAsset(mat, path);
    }

    [MenuItem("Tools/OnlyUp/1. Import Modular Kit")]
    public static void ImportModularKit()
    {
        EnsureMaterials();
        AssetDatabase.Refresh();
        Directory.CreateDirectory(PrefabDir);

        foreach (string path in Directory.GetFiles(ModelDir, "*.fbx"))
        {
            string unityPath = path.Replace("\\", "/");
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(unityPath);
            if (model == null) continue;

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
            string assetName = Path.GetFileNameWithoutExtension(path);

            foreach (MeshRenderer mr in inst.GetComponentsInChildren<MeshRenderer>())
            {
                Material[] mats = mr.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    string clean = mats[i].name.Split('.')[0];
                    Material targetMat = AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/{clean}.mat");
                    if (targetMat != null) mats[i] = targetMat;
                }
                mr.sharedMaterials = mats;
            }

            foreach (MeshFilter mf in inst.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.gameObject.GetComponent<Collider>() != null) continue;
                if (assetName.StartsWith("House_"))
                {
                    mf.gameObject.AddComponent<BoxCollider>();
                }
                else if (assetName.Contains("Stairs") || assetName.Contains("Gear") || assetName.Contains("Pipe"))
                {
                    var mc = mf.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                }
                else
                {
                    mf.gameObject.AddComponent<BoxCollider>();
                }
            }

            PrefabUtility.SaveAsPrefabAsset(inst, $"{PrefabDir}/{assetName}.prefab");
            Object.DestroyImmediate(inst);
        }

        AssetDatabase.SaveAssets();
    }

    [MenuItem("Tools/OnlyUp/2. Generate Sample Tower")]
    public static void GenerateSampleTower()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        new GameObject("Directional Light").AddComponent<Light>().type = LightType.Directional;

        GameObject scaffold  = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/Mod_Scaffold_2x3m.prefab");
        GameObject platform  = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/Mod_Platform_4x4.prefab");
        GameObject stairs    = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/Mod_Stairs_3m.prefab");
        GameObject container = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/Mod_Container_6m.prefab");
        GameObject gear      = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/Mod_Gear_3m.prefab");
        GameObject house     = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/House_019c85d9_clean.prefab");

        GameObject root = new GameObject("Tower_Chunk_01");
        for (int f = 0; f < 8; f++)
        {
            float y = f * 3.0f;
            if (scaffold != null)
                ((GameObject)PrefabUtility.InstantiatePrefab(scaffold, root.transform)).transform.localPosition = new Vector3(0, y, 0);
            if (platform != null && f % 2 == 0)
                ((GameObject)PrefabUtility.InstantiatePrefab(platform, root.transform)).transform.localPosition = new Vector3(0, y, 0);
            if (stairs != null)
            {
                var st = (GameObject)PrefabUtility.InstantiatePrefab(stairs, root.transform);
                st.transform.localPosition = new Vector3(0, y, 0);
                st.transform.localRotation = Quaternion.Euler(0, f * 90f, 0);
            }
            if (container != null && f == 3)
                ((GameObject)PrefabUtility.InstantiatePrefab(container, root.transform)).transform.localPosition = new Vector3(3.5f, y, 0);
            if (gear != null && f == 6)
                ((GameObject)PrefabUtility.InstantiatePrefab(gear, root.transform)).transform.localPosition = new Vector3(0, y, 2.2f);
        }

        if (house != null)
        {
            var h = (GameObject)PrefabUtility.InstantiatePrefab(house, root.transform);
            h.transform.localPosition = new Vector3(-4.5f, 12.0f, 0);
            h.transform.localScale = Vector3.one * 3.0f;
        }

        Directory.CreateDirectory("Assets/Scenes");
        EditorSceneManager.SaveScene(scene, "Assets/Scenes/SampleTower.unity");
    }

    [MenuItem("Tools/OnlyUp/3. Import All Houses")]
    public static void ImportAllHouses()
    {
        if (!Directory.Exists(HouseModelDir))
        {
            Debug.LogError($"[BuildTools] Missing house model directory: {HouseModelDir}");
            return;
        }

        AssetDatabase.Refresh();
        Directory.CreateDirectory(HouseMatDir);
        Directory.CreateDirectory(HousePrefabDir);

        Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        string[] fbxFiles = Directory.GetFiles(HouseModelDir, "*.fbx");
        System.Array.Sort(fbxFiles);

        int count = 0;
        foreach (string path in fbxFiles)
        {
            string unityPath = path.Replace("\\", "/");
            string assetName = Path.GetFileNameWithoutExtension(path);
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(unityPath);
            if (model == null)
            {
                Debug.LogWarning($"[BuildTools] Failed to load FBX: {unityPath}");
                continue;
            }

            // Locate Albedo, Normal, and AO textures inside <assetName>.fbm and configure crisp import settings
            Texture2D tex = null;
            Texture2D normalTex = null;
            Texture2D aoTex = null;
            string fbmDir = $"{HouseModelDir}/{assetName}.fbm";
            if (Directory.Exists(fbmDir))
            {
                foreach (string file in Directory.GetFiles(fbmDir))
                {
                    string ext = Path.GetExtension(file).ToLowerInvariant();
                    if (ext != ".png" && ext != ".jpg" && ext != ".jpeg") continue;

                    string texUnityPath = file.Replace("\\", "/");
                    string lowerName = Path.GetFileNameWithoutExtension(file).ToLowerInvariant();
                    bool isNormal = lowerName.EndsWith("_normal");
                    bool isAo = lowerName.EndsWith("_ao");

                    ConfigureCrispTextureImporter(texUnityPath, isNormal, isAo);

                    var loaded = AssetDatabase.LoadAssetAtPath<Texture2D>(texUnityPath);
                    if (loaded == null) continue;
                    if (isNormal) normalTex = loaded;
                    else if (isAo) aoTex = loaded;
                    else if (tex == null) tex = loaded;
                }
            }

            // Create or update editable URP PBR material with Albedo + Normal + AO
            Material houseMat = null;
            if (tex != null)
            {
                string matPath = $"{HouseMatDir}/{assetName}.mat";
                houseMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (houseMat == null)
                {
                    houseMat = new Material(litShader);
                    AssetDatabase.CreateAsset(houseMat, matPath);
                }
                if (houseMat.HasProperty("_BaseMap"))    houseMat.SetTexture("_BaseMap", tex);
                if (houseMat.HasProperty("_MainTex"))    houseMat.SetTexture("_MainTex", tex);
                if (houseMat.HasProperty("_BaseColor"))  houseMat.SetColor("_BaseColor", Color.white);
                if (houseMat.HasProperty("_Color"))      houseMat.SetColor("_Color", Color.white);
                if (houseMat.HasProperty("_Smoothness")) houseMat.SetFloat("_Smoothness", 0.12f);

                if (normalTex != null && houseMat.HasProperty("_BumpMap"))
                {
                    houseMat.SetTexture("_BumpMap", normalTex);
                    if (houseMat.HasProperty("_BumpScale")) houseMat.SetFloat("_BumpScale", 1.15f);
                    houseMat.EnableKeyword("_NORMALMAP");
                }
                if (aoTex != null && houseMat.HasProperty("_OcclusionMap"))
                {
                    houseMat.SetTexture("_OcclusionMap", aoTex);
                    if (houseMat.HasProperty("_OcclusionStrength")) houseMat.SetFloat("_OcclusionStrength", 0.55f);
                    houseMat.EnableKeyword("_OCCLUSIONMAP");
                }
                EditorUtility.SetDirty(houseMat);
            }

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
            if (houseMat != null)
            {
                foreach (MeshRenderer mr in inst.GetComponentsInChildren<MeshRenderer>())
                {
                    Material[] mats = new Material[mr.sharedMaterials.Length];
                    for (int i = 0; i < mats.Length; i++) mats[i] = houseMat;
                    mr.sharedMaterials = mats;
                }
            }

            foreach (MeshFilter mf in inst.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                foreach (Collider existing in mf.gameObject.GetComponents<Collider>())
                {
                    Object.DestroyImmediate(existing);
                }
                var mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                mc.convex = false;
            }

            PrefabUtility.SaveAsPrefabAsset(inst, $"{HousePrefabDir}/{assetName}.prefab");
            Object.DestroyImmediate(inst);
            count++;
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"[BuildTools] Imported {count} house prefabs into {HousePrefabDir}");
    }

    public static void ConfigureCrispTextureImporter(string assetPath, bool isNormal, bool isAo)
    {
        var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer == null) return;

        bool dirty = false;
        TextureImporterType desiredType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        if (importer.textureType != desiredType) { importer.textureType = desiredType; dirty = true; }
        if (importer.maxTextureSize < 2048)      { importer.maxTextureSize = 2048; dirty = true; }
        if (importer.anisoLevel < 8)             { importer.anisoLevel = 8; dirty = true; }
        if (importer.textureCompression != TextureImporterCompression.CompressedHQ)
        {
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            dirty = true;
        }
        bool desiredSRGB = !isNormal && !isAo;
        if (importer.sRGBTexture != desiredSRGB) { importer.sRGBTexture = desiredSRGB; dirty = true; }

        if (dirty)
        {
            importer.SaveAndReimport();
        }
    }

    [MenuItem("Tools/OnlyUp/4. Generate House Showcase Scene")]
    public static void GenerateHouseShowcase()
    {
        if (!Directory.Exists(HousePrefabDir))
        {
            ImportAllHouses();
        }

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var lightGo = new GameObject("Directional Light");
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

        GameObject root = new GameObject("Houses_Showcase");
        string[] prefabs = Directory.GetFiles(HousePrefabDir, "*.prefab");
        System.Array.Sort(prefabs);

        const int columns = 8;
        const float spacing = 8.0f;
        const float scale = 3.0f;

        for (int i = 0; i < prefabs.Length; i++)
        {
            string unityPath = prefabs[i].Replace("\\", "/");
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(unityPath);
            if (prefab == null) continue;

            int col = i % columns;
            int row = i / columns;
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
            inst.transform.localPosition = new Vector3(col * spacing, 0f, row * spacing);
            inst.transform.localScale = Vector3.one * scale;
        }

        Directory.CreateDirectory("Assets/Scenes");
        EditorSceneManager.SaveScene(scene, "Assets/Scenes/HouseShowcase.unity");
        Debug.Log($"[BuildTools] Saved HouseShowcase.unity with {prefabs.Length} houses.");
    }
}
