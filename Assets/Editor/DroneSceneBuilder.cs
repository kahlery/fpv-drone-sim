using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// One-shot tool that assembles the FPV drone sim scene: low-poly drone,
// ground/trees/race gates, FPV camera with drone-feel post-fx, and the
// mobile touch UI (joysticks + OSD). Safe to re-run; reuses existing
// assets by path instead of duplicating them.
public static class DroneSceneBuilder
{
    const string ScenePath = "Assets/Scenes/SampleScene.unity";
    const string MaterialsFolder = "Assets/Art/Materials";
    const string ProfilesFolder = "Assets/Art/Profiles";
    const string TexturesFolder = "Assets/Art/Textures";
    const string IconsFolder = "Assets/Art/Icons";
    const string EnvironmentModelsFolder = "Assets/Art/Environment/Models";
    const string GroundTexturePath = "Assets/Art/Textures/Ground/GroundGrass_Albedo.jpg";

    // Free CC0 Kenney Nature Kit models (Assets/Art/Environment/Kenney_NatureKit_License.txt)
    // dropped in to replace the old primitive-built trees/rocks/foliage.
    static readonly string[] TreeModelNames =
    {
        "tree_pineTallA_detailed", "tree_pineTallB_detailed", "tree_pineRoundA",
        "tree_pineRoundC", "tree_oak", "tree_detailed",
    };
    static readonly string[] RockModelNames =
    {
        "rock_largeA", "rock_largeC", "rock_largeE", "rock_smallA", "rock_smallD", "rock_tallB",
    };
    static readonly string[] FoliageModelNames =
    {
        "plant_bushLarge", "plant_bushDetailed", "grass_large", "flower_yellowA", "flower_purpleA",
    };

    // Kenney Nature Kit FBX files carry UnitScaleFactor 10 (1 file unit =
    // 10cm) in their metadata, so with useFileScale on they import at
    // roughly 1/10 the size their vertex data suggests - a "tall pine"
    // lands around 1-1.5m instead of reading as an actual tree next to
    // the drone. This corrects back up to a believable scale on top of
    // the per-instance random variation below.
    const float EnvironmentModelScale = 4f;

    // Classic analog-goggle OSD green, plus warning tones reused across
    // the HUD readouts.
    static readonly Color OsdGreen = new Color(0.25f, 1f, 0.35f);
    static readonly Color OsdAmber = new Color(1f, 0.75f, 0.2f);
    static readonly Color OsdRed = new Color(1f, 0.3f, 0.25f);

    class Mats
    {
        public Material GateA, GateB, Body, Arm, MotorPod, Propeller, Accent;
        public Material Concrete, RustMetal, Sandbag, Barrel;
        public Material TankHull, TankTrack, RedStar;
    }

    [MenuItem("Tools/Drone Sim/Build Scene")]
    public static void Build()
    {
        // Make sure newly-added source assets (e.g. a shader dropped in
        // outside the editor) are imported before anything below looks
        // them up by name.
        AssetDatabase.Refresh();

        EnsureFolders();
        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        RemoveExisting("Main Camera");
        RemoveExisting("Global Volume");
        RemoveExisting("Ground");
        RemoveExisting("Trees");
        RemoveExisting("Rocks");
        RemoveExisting("Foliage");
        RemoveExisting("Gates");
        RemoveExisting("Outpost");
        RemoveExisting("Tank");
        RemoveExisting("Drone");
        RemoveExisting("HUD Canvas");
        RemoveExisting("EventSystem");

        ConfigurePlayerSettings();
        BuildAppIcon();

        Mats mats = BuildMaterials();
        ConfigureEnvironmentLighting();

        BuildGround(mats);
        BuildTrees(30);
        BuildRocksAndFoliage(34);
        BuildGates(mats, 6);
        BuildOutpost(mats);
        BuildTank(mats);

        MarkStaticRecursive(GameObject.Find("Outpost"));

        GameObject drone = BuildDrone(mats);
        BuildFpvCamera(drone);
        BuildUI(drone);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("DroneSceneBuilder: build complete.");
    }

    static void EnsureFolders()
    {
        CreateFolderIfMissing("Assets", "Art");
        CreateFolderIfMissing("Assets/Art", "Materials");
        CreateFolderIfMissing("Assets/Art", "Profiles");
        CreateFolderIfMissing("Assets/Art", "Textures");
        CreateFolderIfMissing("Assets/Art", "Icons");
    }

    static void CreateFolderIfMissing(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder($"{parent}/{name}"))
            AssetDatabase.CreateFolder(parent, name);
    }

    static void RemoveExisting(string name)
    {
        GameObject go = GameObject.Find(name);
        if (go != null) UnityEngine.Object.DestroyImmediate(go);
    }

    static void ConfigurePlayerSettings()
    {
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;

        // Was left on "Automatic" (ties the shipped target API level to
        // whatever SDK happens to be installed on the build machine)
        // instead of an explicit version - Play Store enforces a minimum
        // target API each year, so pin to a known-current one instead.
        PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel36;

        // Custom splash background so the default Unity splash doesn't
        // flash a mismatched white/gray frame before the app's own
        // black-and-OSD-green look kicks in. Full splash removal/logo
        // customization is a Pro-only feature, so this is wrapped
        // defensively and just no-ops on Personal rather than failing
        // the whole build.
        try
        {
            PlayerSettings.SplashScreen.backgroundColor = new Color(0.015f, 0.03f, 0.02f, 1f);
            PlayerSettings.SplashScreen.blurBackgroundImage = false;
        }
        catch (Exception e)
        {
            Debug.LogWarning($"DroneSceneBuilder: could not set splash background color ({e.Message}). Set it manually in Player Settings > Splash Image.");
        }
    }

    // Subtle depth cue so the (currently untouched default procedural)
    // skybox doesn't just cut off into flat color at the world's edge -
    // cheap on mobile since URP's fog is a single fragment-shader term,
    // no extra draw calls or textures.
    static void ConfigureEnvironmentLighting()
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(0.62f, 0.68f, 0.6f);
        RenderSettings.fogStartDistance = 90f;
        RenderSettings.fogEndDistance = 260f;
    }

    // ---------------------------------------------------------------
    // App icon
    // ---------------------------------------------------------------

    // Procedural "mono" app icon in the game's own OSD green-on-black
    // language: a badge ring with cardinal ticks (the joystick reticle
    // motif) framing an X-frame quad glyph (body + 4 arms + motor rings,
    // matching the actual drone's arm layout in BuildDrone). Generates
    // three PNGs:
    //   AppIcon.png           - opaque 512x512, ready to upload directly
    //                            as the Play Store listing icon.
    //   AppIconForeground.png - glyph only, transparent background.
    //   AppIconBackground.png - background only, no glyph.
    // Foreground/background are for Android's adaptive icon, which needs
    // manual wiring: Player Settings > Android > Icon > Adaptive, drop
    // each PNG into its layer slot. That per-layer API is version-fragile
    // enough (and unverifiable without running the Editor) that it's not
    // worth scripting blind - unlike the single flat icon slot below,
    // which uses the long-stable SetIconsForTargetGroup overload.
    static void BuildAppIcon()
    {
        const int size = 512;
        Vector2 center = new Vector2(size / 2f, size / 2f);
        float half = size / 2f;

        Color bgDeep = new Color(0.015f, 0.03f, 0.02f, 1f);
        Color bgEdge = Color.black;
        Color glow = new Color(0.3f, 1f, 0.42f, 1f);

        const float ringRadius = 220f;
        const float ringHalfThickness = 6f;
        const float tickInner = 196f;
        const float tickOuter = 226f;
        const float tickHalfThickness = 4f;
        const float bodyRadius = 30f;
        const float armStart = 34f;
        const float armEnd = 150f;
        const float armHalfThickness = 8f;
        const float motorRadius = 32f;
        const float motorHalfThickness = 6f;

        Vector2[] armDirs = new Vector2[4];
        for (int i = 0; i < 4; i++)
        {
            float ang = (45f + i * 90f) * Mathf.Deg2Rad;
            armDirs[i] = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
        }

        Texture2D full = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Texture2D foreground = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Texture2D background = new Texture2D(size, size, TextureFormat.RGBA32, false);

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                float distFromCenter = Vector2.Distance(p, center);

                Color bgCol = Color.Lerp(bgDeep, bgEdge, Mathf.Clamp01(distFromCenter / half));

                float coverage = RingCoverage(distFromCenter, ringRadius, ringHalfThickness);
                coverage = Mathf.Max(coverage, DiscCoverage(distFromCenter, bodyRadius));

                foreach (Vector2 dir in armDirs)
                {
                    Vector2 tip = center + dir * armEnd;
                    coverage = Mathf.Max(coverage, StrokeCoverage(DistToSegment(p, center + dir * armStart, tip), armHalfThickness));
                    coverage = Mathf.Max(coverage, RingCoverage(Vector2.Distance(p, tip), motorRadius, motorHalfThickness));
                }

                for (int i = 0; i < 4; i++)
                {
                    float ang = i * 90f * Mathf.Deg2Rad;
                    Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                    coverage = Mathf.Max(coverage, StrokeCoverage(DistToSegment(p, center + dir * tickInner, center + dir * tickOuter), tickHalfThickness));
                }

                Color blended = Color.Lerp(bgCol, glow, coverage);
                full.SetPixel(x, y, new Color(blended.r, blended.g, blended.b, 1f));
                background.SetPixel(x, y, bgCol);
                foreground.SetPixel(x, y, new Color(glow.r, glow.g, glow.b, coverage));
            }
        }

        full.Apply();
        foreground.Apply();
        background.Apply();

        SaveIconTexture(full, "AppIcon.png");
        SaveIconTexture(foreground, "AppIconForeground.png");
        SaveIconTexture(background, "AppIconBackground.png");

        UnityEngine.Object.DestroyImmediate(full);
        UnityEngine.Object.DestroyImmediate(foreground);
        UnityEngine.Object.DestroyImmediate(background);

        Texture2D mainIcon = AssetDatabase.LoadAssetAtPath<Texture2D>($"{IconsFolder}/AppIcon.png");
        if (mainIcon != null)
        {
            PlayerSettings.SetIconsForTargetGroup(BuildTargetGroup.Unknown, new[] { mainIcon });
            PlayerSettings.SetIconsForTargetGroup(BuildTargetGroup.Android, new[] { mainIcon });
        }

        ConfigureAdaptiveIcon();
    }

    // AppIconForeground/AppIconBackground are generated above for exactly
    // this purpose, but wiring them into Android's Adaptive Icon slot
    // (Player Settings > Android > Icon > Adaptive) needs the
    // AndroidPlatformIconKind/PlatformIcon API, which only exists when the
    // Android Build Support module is installed - it's not present on
    // every machine that runs this tool (this one included), so a
    // hard-coded call here would fail to compile for anyone without that
    // module. Left as a manual step; do it once before the Play Store
    // submission build: Player Settings > Android > Icon > Adaptive,
    // drop AppIconBackground.png in Background and AppIconForeground.png
    // in Foreground.
    static void ConfigureAdaptiveIcon()
    {
        string bgPath = $"{IconsFolder}/AppIconBackground.png";
        string fgPath = $"{IconsFolder}/AppIconForeground.png";
        if (AssetDatabase.LoadAssetAtPath<Texture2D>(bgPath) == null || AssetDatabase.LoadAssetAtPath<Texture2D>(fgPath) == null) return;

        Debug.Log($"DroneSceneBuilder: adaptive icon layers ready at {bgPath} / {fgPath} - assign them manually in Player Settings > Android > Icon > Adaptive before the Play Store build (needs the Android Build Support module, which isn't installed in every Editor).");
    }

    static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 0.0001f));
        return Vector2.Distance(p, a + ab * t);
    }

    // Soft-edged stroke/disc/ring coverage, same anti-aliasing style as
    // GetCircleSprite/GetRingSprite below - a ~2px falloff band instead
    // of a hard cutoff.
    static float StrokeCoverage(float dist, float halfThickness) => Mathf.Clamp01((halfThickness - dist) * 0.5f + 0.5f);
    static float DiscCoverage(float dist, float radius) => Mathf.Clamp01((radius - dist) * 0.5f + 0.5f);
    static float RingCoverage(float dist, float radius, float halfThickness) => StrokeCoverage(Mathf.Abs(dist - radius), halfThickness);

    static void SaveIconTexture(Texture2D tex, string fileName)
    {
        string path = $"{IconsFolder}/{fileName}";
        File.WriteAllBytes(path, tex.EncodeToPNG());
        AssetDatabase.ImportAsset(path);

        TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Default;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.maxTextureSize = 512;
        importer.SaveAndReimport();
    }

    // ---------------------------------------------------------------
    // Materials
    // ---------------------------------------------------------------

    static Mats BuildMaterials()
    {
        return new Mats
        {
            GateA = CreateMat("Mat_GateOrange", new Color(0.95f, 0.35f, 0.05f)),
            GateB = CreateMat("Mat_GateWhite", new Color(0.85f, 0.85f, 0.85f)),
            Body = CreateMat("Mat_DroneBody", new Color(0.12f, 0.12f, 0.14f)),
            Arm = CreateMat("Mat_DroneArm", new Color(0.2f, 0.2f, 0.22f)),
            MotorPod = CreateMat("Mat_DroneMotor", new Color(0.05f, 0.05f, 0.05f)),
            Propeller = CreateMat("Mat_DroneProp", new Color(0.04f, 0.04f, 0.04f)),
            Accent = CreateMat("Mat_DroneAccent", new Color(0.9f, 0.15f, 0.1f)),
            Concrete = CreateMat("Mat_Concrete", new Color(0.55f, 0.55f, 0.52f)),
            RustMetal = CreateMat("Mat_RustMetal", new Color(0.32f, 0.17f, 0.1f)),
            Sandbag = CreateMat("Mat_Sandbag", new Color(0.62f, 0.56f, 0.38f)),
            Barrel = CreateMat("Mat_Barrel", new Color(0.45f, 0.12f, 0.08f)),
            TankHull = CreateMat("Mat_TankHull", new Color(0.22f, 0.26f, 0.15f)),
            TankTrack = CreateMat("Mat_TankTrack", new Color(0.08f, 0.08f, 0.08f)),
            RedStar = CreateDecalMat("Mat_RedStar", GetRedStarTexture()),
        };
    }

    // Alpha-clipped decal material (red star insignia) rather than a
    // full transparent Surface Type - avoids having to hand-set URP's
    // transparency blend/keyword combo from script, which is fragile
    // across URP versions; cutout only needs _AlphaClip + _ALPHATEST_ON.
    static Material CreateDecalMat(string name, Texture2D texture)
    {
        string path = $"{MaterialsFolder}/{name}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.SetTexture("_BaseMap", texture);
        mat.SetFloat("_Smoothness", 0.1f);
        mat.SetFloat("_Metallic", 0f);
        mat.SetFloat("_AlphaClip", 1f);
        mat.SetFloat("_Cutoff", 0.5f);
        mat.EnableKeyword("_ALPHATEST_ON");
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static Material CreateMat(string name, Color color)
    {
        string path = $"{MaterialsFolder}/{name}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.color = color;
        mat.SetFloat("_Smoothness", 0.15f);
        mat.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // ---------------------------------------------------------------
    // Environment
    // ---------------------------------------------------------------

    static void BuildGround(Mats m)
    {
        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.position = Vector3.zero;
        ground.transform.localScale = new Vector3(20f, 1f, 20f);
        ground.GetComponent<Renderer>().sharedMaterial = GetGroundMaterial();
        GameObjectUtility.SetStaticEditorFlags(ground, StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic | StaticEditorFlags.NavigationStatic);
    }

    // Ground material uses the plane's built-in UVs (a 10x10 unit quad
    // before the transform scale above), so tiling here is expressed in
    // world units per texture repeat rather than a flat multiplier.
    static Material GetGroundMaterial()
    {
        string path = $"{MaterialsFolder}/Mat_Ground.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(mat, path);
        }

        Texture2D groundTex = AssetDatabase.LoadAssetAtPath<Texture2D>(GroundTexturePath);
        if (groundTex != null)
        {
            mat.SetTexture("_BaseMap", groundTex);
            // Plane is 10x10 units at scale 1; overall ground spans ~200x200
            // world units (scale 20), so this repeats the texture roughly
            // every 5 units - dense enough to read as ground, not a smear.
            mat.SetTextureScale("_BaseMap", new Vector2(40f, 40f));
        }
        mat.color = Color.white;
        mat.SetFloat("_Smoothness", 0.08f);
        mat.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static void BuildTrees(int count)
    {
        GameObject[] treePrefabs = LoadModels(TreeModelNames);
        if (treePrefabs.Length == 0) return;

        GameObject parent = new GameObject("Trees");
        var rng = new System.Random(12345);
        for (int i = 0; i < count; i++)
        {
            float angle = (float)(rng.NextDouble() * Math.PI * 2.0);
            float radius = 30f + (float)rng.NextDouble() * 50f;
            Vector3 pos = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
            GameObject prefab = treePrefabs[rng.Next(treePrefabs.Length)];
            float scale = (0.8f + (float)rng.NextDouble() * 0.9f) * EnvironmentModelScale;
            SpawnModel(parent.transform, prefab, pos, (float)(rng.NextDouble() * 360.0), scale);
        }
    }

    // Rocks and low foliage clutter scattered in the same ring as the
    // trees, kept clear of the gate circuit (radius 40) and the outpost
    // (around 58,24) so they read as scenery, not obstacles.
    static void BuildRocksAndFoliage(int count)
    {
        GameObject[] rockPrefabs = LoadModels(RockModelNames);
        GameObject[] foliagePrefabs = LoadModels(FoliageModelNames);
        if (rockPrefabs.Length == 0 && foliagePrefabs.Length == 0) return;

        GameObject rocksParent = new GameObject("Rocks");
        GameObject foliageParent = new GameObject("Foliage");
        var rng = new System.Random(4242);
        Vector2 outpostCenter = new Vector2(58f, 24f);

        for (int i = 0; i < count; i++)
        {
            float angle = (float)(rng.NextDouble() * Math.PI * 2.0);
            float radius = 22f + (float)rng.NextDouble() * 60f;
            Vector3 pos = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);

            if (Vector2.Distance(new Vector2(pos.x, pos.z), outpostCenter) < 20f) continue;

            bool placeRock = rockPrefabs.Length > 0 && (foliagePrefabs.Length == 0 || rng.NextDouble() < 0.4);
            GameObject[] pool = placeRock ? rockPrefabs : foliagePrefabs;
            if (pool.Length == 0) continue;

            GameObject prefab = pool[rng.Next(pool.Length)];
            float scale = (0.7f + (float)rng.NextDouble() * 0.8f) * EnvironmentModelScale;
            SpawnModel((placeRock ? rocksParent : foliageParent).transform, prefab, pos, (float)(rng.NextDouble() * 360.0), scale);
        }
    }

    static GameObject[] LoadModels(string[] names)
    {
        var loaded = new System.Collections.Generic.List<GameObject>(names.Length);
        foreach (string n in names)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{EnvironmentModelsFolder}/{n}.fbx");
            if (prefab != null) loaded.Add(prefab);
            else Debug.LogWarning($"DroneSceneBuilder: environment model '{n}.fbx' not found under {EnvironmentModelsFolder}, skipping.");
        }
        return loaded.ToArray();
    }

    static void SpawnModel(Transform parent, GameObject prefab, Vector3 pos, float yRotation, float scale)
    {
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        instance.name = prefab.name;
        instance.transform.position = pos;
        instance.transform.rotation = Quaternion.Euler(0f, yRotation, 0f);
        instance.transform.localScale = Vector3.one * scale;
        MarkStaticRecursive(instance);
    }

    // Kenney models are single-mesh, but this stays recursive so it also
    // covers the multi-part Gates/Outpost geometry when reused elsewhere -
    // baked lighting only applies to GameObjects that are themselves
    // marked static, not just their parent.
    static void MarkStaticRecursive(GameObject go)
    {
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic);
        foreach (Transform child in go.transform) MarkStaticRecursive(child.gameObject);
    }

    static void BuildGates(Mats m, int count)
    {
        GameObject parent = new GameObject("Gates");
        float radius = 40f;
        for (int i = 0; i < count; i++)
        {
            float angle = i * Mathf.PI * 2f / count;
            Vector3 pos = new Vector3(Mathf.Cos(angle) * radius, 5f, Mathf.Sin(angle) * radius);
            Vector3 tangent = new Vector3(-Mathf.Sin(angle), 0f, Mathf.Cos(angle));
            Quaternion rot = Quaternion.LookRotation(tangent, Vector3.up);
            BuildGate(parent.transform, pos, rot, m, i);
        }
    }

    static void BuildGate(Transform parent, Vector3 pos, Quaternion rot, Mats m, int index)
    {
        GameObject gate = new GameObject($"Gate_{index:00}");
        gate.transform.SetParent(parent);
        gate.transform.SetPositionAndRotation(pos, rot);

        const float width = 6f, height = 6f, barThickness = 0.35f;
        Material mat = index % 2 == 0 ? m.GateA : m.GateB;

        CreateGateBar(gate.transform, "Top", new Vector3(0f, height * 0.5f, 0f), new Vector3(width, barThickness, barThickness), mat);
        CreateGateBar(gate.transform, "Bottom", new Vector3(0f, -height * 0.5f, 0f), new Vector3(width, barThickness, barThickness), mat);
        CreateGateBar(gate.transform, "Left", new Vector3(-width * 0.5f, 0f, 0f), new Vector3(barThickness, height, barThickness), mat);
        CreateGateBar(gate.transform, "Right", new Vector3(width * 0.5f, 0f, 0f), new Vector3(barThickness, height, barThickness), mat);
    }

    static void CreateGateBar(Transform parent, string name, Vector3 localPos, Vector3 size, Material mat)
    {
        GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bar.name = name;
        bar.transform.SetParent(parent, false);
        bar.transform.localPosition = localPos;
        bar.transform.localScale = size;
        bar.GetComponent<Renderer>().sharedMaterial = mat;
    }

    // A small war-zone outpost - watchtower plus a checkpoint of concrete
    // barriers, sandbags, oil drums and a collapsed wall - sitting just
    // outside the gate circuit so it doesn't block racing, but is close
    // enough to fly over to and crash into. Colliders are left on (unlike
    // the tree/drone cosmetic parts) since these are meant to be
    // obstacles, not just scenery.
    static void BuildOutpost(Mats m)
    {
        GameObject parent = new GameObject("Outpost");
        Vector3 basePos = new Vector3(58f, 0f, 24f);

        BuildWatchtower(parent.transform, basePos, m);
        BuildCheckpoint(parent.transform, basePos + new Vector3(-16f, 0f, -8f), m);
    }

    static void BuildWatchtower(Transform parent, Vector3 basePos, Mats m)
    {
        GameObject tower = new GameObject("Watchtower");
        tower.transform.SetParent(parent, false);
        tower.transform.position = basePos;

        const float legHeight = 6f;
        const float legSpread = 1.8f;
        Vector2[] corners = { new Vector2(1, 1), new Vector2(-1, 1), new Vector2(-1, -1), new Vector2(1, -1) };

        foreach (Vector2 c in corners)
        {
            GameObject leg = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            leg.name = "Leg";
            leg.transform.SetParent(tower.transform, false);
            leg.transform.localScale = new Vector3(0.12f, legHeight * 0.5f, 0.12f);
            leg.transform.localPosition = new Vector3(c.x * legSpread, legHeight * 0.5f, c.y * legSpread);
            leg.GetComponent<Renderer>().sharedMaterial = m.RustMetal;
        }

        GameObject platform = GameObject.CreatePrimitive(PrimitiveType.Cube);
        platform.name = "Platform";
        platform.transform.SetParent(tower.transform, false);
        platform.transform.localScale = new Vector3(legSpread * 2f + 0.6f, 0.25f, legSpread * 2f + 0.6f);
        platform.transform.localPosition = new Vector3(0f, legHeight, 0f);
        platform.GetComponent<Renderer>().sharedMaterial = m.Concrete;

        GameObject roof = GameObject.CreatePrimitive(PrimitiveType.Cube);
        roof.name = "Roof";
        roof.transform.SetParent(tower.transform, false);
        roof.transform.localScale = new Vector3(legSpread * 2f + 1f, 0.15f, legSpread * 2f + 1f);
        roof.transform.localPosition = new Vector3(0f, legHeight + 2.6f, 0f);
        roof.GetComponent<Renderer>().sharedMaterial = m.RustMetal;

        foreach (Vector2 c in corners)
        {
            GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            post.name = "RoofPost";
            post.transform.SetParent(tower.transform, false);
            post.transform.localScale = new Vector3(0.05f, 1.3f, 0.05f);
            post.transform.localPosition = new Vector3(c.x * legSpread * 0.85f, legHeight + 1.3f, c.y * legSpread * 0.85f);
            post.GetComponent<Renderer>().sharedMaterial = m.RustMetal;
        }
    }

    static void BuildCheckpoint(Transform parent, Vector3 basePos, Mats m)
    {
        GameObject checkpoint = new GameObject("Checkpoint");
        checkpoint.transform.SetParent(parent, false);
        checkpoint.transform.position = basePos;

        var rng = new System.Random(777);

        // Concrete jersey-barrier wall forming a rough L-shaped chicane.
        for (int i = 0; i < 6; i++)
        {
            GameObject barrier = GameObject.CreatePrimitive(PrimitiveType.Cube);
            barrier.name = $"Barrier_{i}";
            barrier.transform.SetParent(checkpoint.transform, false);
            barrier.transform.localScale = new Vector3(1.8f, 1f, 0.5f);
            barrier.transform.localPosition = new Vector3(i * 2f, 0.5f, 0f);
            barrier.GetComponent<Renderer>().sharedMaterial = m.Concrete;
        }
        for (int i = 0; i < 4; i++)
        {
            GameObject barrier = GameObject.CreatePrimitive(PrimitiveType.Cube);
            barrier.name = $"BarrierSide_{i}";
            barrier.transform.SetParent(checkpoint.transform, false);
            barrier.transform.localScale = new Vector3(0.5f, 1f, 1.8f);
            barrier.transform.localPosition = new Vector3(10f, 0.5f, -(i * 2f + 1f));
            barrier.GetComponent<Renderer>().sharedMaterial = m.Concrete;
        }

        // Sandbag stack in the corner.
        for (int i = 0; i < 3; i++)
        {
            GameObject bag = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bag.name = $"Sandbag_{i}";
            bag.transform.SetParent(checkpoint.transform, false);
            bag.transform.localScale = new Vector3(0.5f, 0.28f, 0.32f);
            bag.transform.localPosition = new Vector3(-1.2f + i * 0.05f, 0.15f + i * 0.28f, 1.2f);
            bag.transform.localRotation = Quaternion.Euler(0f, (float)(rng.NextDouble() * 10.0 - 5.0), 0f);
            bag.GetComponent<Renderer>().sharedMaterial = m.Sandbag;
        }

        // Scattered oil drums.
        for (int i = 0; i < 4; i++)
        {
            GameObject barrel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            barrel.name = $"Barrel_{i}";
            barrel.transform.SetParent(checkpoint.transform, false);
            barrel.transform.localScale = new Vector3(0.35f, 0.5f, 0.35f);
            float x = 3f + (float)rng.NextDouble() * 6f;
            float z = -2f + (float)rng.NextDouble() * 4f;
            barrel.transform.localPosition = new Vector3(x, 0.5f, z);
            barrel.GetComponent<Renderer>().sharedMaterial = m.Barrel;
        }

        // A tilted, half-collapsed wall segment to suggest battle damage.
        GameObject ruinWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ruinWall.name = "RuinedWall";
        ruinWall.transform.SetParent(checkpoint.transform, false);
        ruinWall.transform.localScale = new Vector3(4f, 3f, 0.3f);
        ruinWall.transform.localPosition = new Vector3(6f, 1.4f, 6f);
        ruinWall.transform.localRotation = Quaternion.Euler(0f, 20f, 8f);
        ruinWall.GetComponent<Renderer>().sharedMaterial = m.Concrete;
    }

    // A derelict low-poly Russian/Soviet-style main battle tank (T-72-ish
    // silhouette: olive-drab hull/turret, sloped glacis plate, low round
    // turret) marked with red star roundels on the turret sides, sitting
    // on the flank opposite the Outpost, just outside the gate circuit
    // like it, so it reads as another war-zone obstacle rather than
    // blocking the race line. Colliders are left on for the same reason
    // as the Outpost: it's meant to be flown around/into, not just
    // scenery.
    static void BuildTank(Mats m)
    {
        GameObject tank = new GameObject("Tank");
        Vector3 basePos = new Vector3(-58f, 0f, -24f);
        Vector3 lookDir = new Vector3(-basePos.x, 0f, -basePos.z).normalized;
        tank.transform.position = basePos;
        tank.transform.rotation = Quaternion.LookRotation(lookDir, Vector3.up);

        const float hullLength = 4.2f, hullWidth = 2.2f, hullHeight = 0.9f;
        const float trackHeight = 0.55f, trackWidth = 0.5f;
        float hullY = trackHeight * 0.5f + hullHeight * 0.5f;

        GameObject hull = GameObject.CreatePrimitive(PrimitiveType.Cube);
        hull.name = "Hull";
        hull.transform.SetParent(tank.transform, false);
        hull.transform.localScale = new Vector3(hullWidth, hullHeight, hullLength);
        hull.transform.localPosition = new Vector3(0f, hullY, 0f);
        hull.GetComponent<Renderer>().sharedMaterial = m.TankHull;

        GameObject glacis = GameObject.CreatePrimitive(PrimitiveType.Cube);
        glacis.name = "Glacis";
        glacis.transform.SetParent(tank.transform, false);
        glacis.transform.localScale = new Vector3(hullWidth * 0.98f, 0.9f, 1.3f);
        glacis.transform.localRotation = Quaternion.Euler(35f, 0f, 0f);
        glacis.transform.localPosition = new Vector3(0f, hullY + 0.15f, hullLength * 0.5f + 0.15f);
        glacis.GetComponent<Renderer>().sharedMaterial = m.TankHull;

        foreach (float side in new[] { -1f, 1f })
        {
            GameObject track = GameObject.CreatePrimitive(PrimitiveType.Cube);
            track.name = side < 0 ? "TrackLeft" : "TrackRight";
            track.transform.SetParent(tank.transform, false);
            track.transform.localScale = new Vector3(trackWidth, trackHeight, hullLength + 0.6f);
            track.transform.localPosition = new Vector3(side * (hullWidth * 0.5f + trackWidth * 0.5f - 0.1f), trackHeight * 0.5f, 0f);
            track.GetComponent<Renderer>().sharedMaterial = m.TankTrack;
        }

        const float turretDiameter = 1.7f, turretHeight = 0.7f;
        float turretY = hullY + hullHeight * 0.5f + turretHeight * 0.5f;

        GameObject turret = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        turret.name = "Turret";
        turret.transform.SetParent(tank.transform, false);
        turret.transform.localScale = new Vector3(turretDiameter * 0.5f, turretHeight * 0.5f, turretDiameter * 0.5f);
        turret.transform.localPosition = new Vector3(0f, turretY, -0.3f);
        turret.GetComponent<Renderer>().sharedMaterial = m.TankHull;

        const float barrelLength = 3.4f;
        GameObject barrel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        barrel.name = "Barrel";
        barrel.transform.SetParent(tank.transform, false);
        barrel.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        barrel.transform.localScale = new Vector3(0.09f, barrelLength * 0.5f, 0.09f);
        barrel.transform.localPosition = new Vector3(0f, turretY, -0.3f + turretDiameter * 0.5f + barrelLength * 0.5f);
        barrel.GetComponent<Renderer>().sharedMaterial = m.TankTrack;

        GameObject hatch = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        hatch.name = "Hatch";
        hatch.transform.SetParent(tank.transform, false);
        hatch.transform.localScale = new Vector3(0.35f, 0.06f, 0.35f);
        hatch.transform.localPosition = new Vector3(0.4f, turretY + turretHeight * 0.5f + 0.06f, -0.5f);
        hatch.GetComponent<Renderer>().sharedMaterial = m.TankTrack;

        GameObject antenna = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        antenna.name = "Antenna";
        antenna.transform.SetParent(tank.transform, false);
        antenna.transform.localScale = new Vector3(0.015f, 0.9f, 0.015f);
        antenna.transform.localPosition = new Vector3(-0.55f, turretY + turretHeight * 0.5f + 0.9f, -0.6f);
        antenna.GetComponent<Renderer>().sharedMaterial = m.TankTrack;

        // Red star roundels on both turret sides - the single most
        // recognizable "this is a Russian tank" cue.
        float turretRadius = turretDiameter * 0.5f;
        BuildStarDecal(tank.transform, new Vector3(turretRadius + 0.01f, turretY, -0.3f), Quaternion.Euler(0f, 90f, 0f), m);
        BuildStarDecal(tank.transform, new Vector3(-(turretRadius + 0.01f), turretY, -0.3f), Quaternion.Euler(0f, -90f, 0f), m);
    }

    static void BuildStarDecal(Transform parent, Vector3 localPos, Quaternion localRot, Mats m)
    {
        GameObject star = GameObject.CreatePrimitive(PrimitiveType.Quad);
        star.name = "RedStar";
        star.transform.SetParent(parent, false);
        star.transform.localPosition = localPos;
        star.transform.localRotation = localRot;
        star.transform.localScale = new Vector3(0.55f, 0.55f, 1f);
        star.GetComponent<Renderer>().sharedMaterial = m.RedStar;
        UnityEngine.Object.DestroyImmediate(star.GetComponent<Collider>());
    }

    // ---------------------------------------------------------------
    // Drone
    // ---------------------------------------------------------------

    static GameObject BuildDrone(Mats m)
    {
        GameObject drone = new GameObject("Drone");
        drone.transform.position = new Vector3(0f, 0.15f, -46f);

        Rigidbody rb = drone.AddComponent<Rigidbody>();
        rb.mass = 1.2f;
        rb.linearDamping = 0f;
        rb.angularDamping = 0.5f;

        BoxCollider col = drone.AddComponent<BoxCollider>();
        col.size = new Vector3(0.5f, 0.18f, 0.5f);

        DroneController controller = drone.AddComponent<DroneController>();

        GameObject visuals = new GameObject("Visuals");
        visuals.transform.SetParent(drone.transform, false);

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = "Body";
        body.transform.SetParent(visuals.transform, false);
        body.transform.localScale = new Vector3(0.32f, 0.12f, 0.4f);
        body.GetComponent<Renderer>().sharedMaterial = m.Body;
        UnityEngine.Object.DestroyImmediate(body.GetComponent<Collider>());

        GameObject canopy = GameObject.CreatePrimitive(PrimitiveType.Cube);
        canopy.name = "Canopy";
        canopy.transform.SetParent(visuals.transform, false);
        canopy.transform.localScale = new Vector3(0.18f, 0.08f, 0.22f);
        canopy.transform.localPosition = new Vector3(0f, 0.1f, 0.05f);
        canopy.GetComponent<Renderer>().sharedMaterial = m.Accent;
        UnityEngine.Object.DestroyImmediate(canopy.GetComponent<Collider>());

        Vector2[] armDirs = { new Vector2(1, 1), new Vector2(-1, 1), new Vector2(-1, -1), new Vector2(1, -1) };
        float[] spinDirs = { 1f, -1f, 1f, -1f };
        const float armLength = 0.42f;

        for (int i = 0; i < 4; i++)
        {
            Vector3 armDirWorld = new Vector3(armDirs[i].normalized.x, 0f, armDirs[i].normalized.y);

            GameObject arm = GameObject.CreatePrimitive(PrimitiveType.Cube);
            arm.name = $"Arm_{i}";
            arm.transform.SetParent(visuals.transform, false);
            arm.transform.localRotation = Quaternion.LookRotation(armDirWorld, Vector3.up);
            arm.transform.localScale = new Vector3(0.07f, 0.05f, armLength);
            arm.transform.localPosition = armDirWorld * (armLength * 0.5f);
            arm.GetComponent<Renderer>().sharedMaterial = m.Arm;
            UnityEngine.Object.DestroyImmediate(arm.GetComponent<Collider>());

            GameObject motor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            motor.name = $"Motor_{i}";
            motor.transform.SetParent(visuals.transform, false);
            motor.transform.localPosition = armDirWorld * armLength;
            motor.transform.localScale = new Vector3(0.08f, 0.04f, 0.08f);
            motor.GetComponent<Renderer>().sharedMaterial = m.MotorPod;
            UnityEngine.Object.DestroyImmediate(motor.GetComponent<Collider>());

            GameObject prop = GameObject.CreatePrimitive(PrimitiveType.Cube);
            prop.name = $"Propeller_{i}";
            prop.transform.SetParent(visuals.transform, false);
            prop.transform.localPosition = armDirWorld * armLength + Vector3.up * 0.035f;
            prop.transform.localScale = new Vector3(0.5f, 0.01f, 0.06f);
            prop.GetComponent<Renderer>().sharedMaterial = m.Propeller;
            UnityEngine.Object.DestroyImmediate(prop.GetComponent<Collider>());

            PropellerSpin spin = prop.AddComponent<PropellerSpin>();
            spin.drone = controller;
            spin.direction = spinDirs[i];
        }

        return drone;
    }

    static void BuildFpvCamera(GameObject drone)
    {
        GameObject camGO = new GameObject("FPV Camera");
        camGO.tag = "MainCamera";
        camGO.transform.SetParent(drone.transform, false);
        camGO.transform.localPosition = new Vector3(0f, 0.08f, 0.22f);
        camGO.transform.localRotation = Quaternion.Euler(-12f, 0f, 0f);

        Camera cam = camGO.AddComponent<Camera>();
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 500f;
        camGO.AddComponent<AudioListener>();

        UniversalAdditionalCameraData camData = camGO.AddComponent<UniversalAdditionalCameraData>();
        camData.renderPostProcessing = true;
        camData.antialiasing = AntialiasingMode.FastApproximateAntialiasing;

        Volume volume = camGO.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 10;
        volume.profile = BuildFxProfile();

        DroneController controller = drone.GetComponent<DroneController>();

        DroneCameraRig rig = camGO.AddComponent<DroneCameraRig>();
        rig.drone = controller;

        DroneCameraFX fx = camGO.AddComponent<DroneCameraFX>();
        fx.drone = controller;
    }

    static VolumeProfile BuildFxProfile()
    {
        string path = $"{ProfilesFolder}/DroneFpvProfile.asset";
        VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
        }

        Configure<Vignette>(profile, v =>
        {
            v.intensity.value = 0.2f;
            v.smoothness.value = 0.75f;
            v.color.value = Color.black;
        });

        Configure<ChromaticAberration>(profile, c => c.intensity.value = 0.05f);

        Configure<LensDistortion>(profile, l =>
        {
            l.intensity.value = -0.1f;
            l.xMultiplier.value = 1f;
            l.yMultiplier.value = 1f;
        });

        Configure<FilmGrain>(profile, f =>
        {
            f.intensity.value = 0.12f;
            f.type.value = FilmGrainLookup.Thin1;
        });

        Configure<MotionBlur>(profile, mb =>
        {
            mb.intensity.value = 0.05f;
            mb.quality.value = MotionBlurQuality.Medium;
        });

        Configure<ColorAdjustments>(profile, ca =>
        {
            ca.postExposure.value = 0.05f;
            ca.saturation.value = -10f;
            ca.contrast.value = 12f;
        });

        EditorUtility.SetDirty(profile);
        return profile;
    }

    static void Configure<T>(VolumeProfile profile, Action<T> configure) where T : VolumeComponent
    {
        if (!profile.TryGet(out T component))
            component = profile.Add<T>(true);
        configure(component);
    }

    // ---------------------------------------------------------------
    // UI
    // ---------------------------------------------------------------

    static void BuildUI(GameObject drone)
    {
        GameObject canvasGO = new GameObject("HUD Canvas");
        Canvas canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;

        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        canvasGO.AddComponent<GraphicRaycaster>();

        if (UnityEngine.Object.FindFirstObjectByType<EventSystem>() == null)
        {
            GameObject es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<InputSystemUIInputModule>();
        }

        DroneController controller = drone.GetComponent<DroneController>();

        CreateFlightPathMarker(canvasGO.transform);

        Joystick throttleStick = CreateJoystick(canvasGO.transform, "ThrottleYawStick", new Vector2(0f, 0f), new Vector2(220f, 190f), 220f);
        throttleStick.recenterX = true;
        throttleStick.recenterY = false;
        throttleStick.restValue = new Vector2(0f, -1f);

        Joystick pitchRollStick = CreateDynamicJoystick(canvasGO.transform, "PitchRollStick", 220f);
        pitchRollStick.recenterX = true;
        pitchRollStick.recenterY = true;
        pitchRollStick.restValue = Vector2.zero;

        Color disarmedButtonColor = new Color(0.08f, 0.35f, 0.16f, 0.92f);
        Color armedButtonColor = new Color(0.55f, 0.08f, 0.08f, 0.92f);

        GameObject armButtonGO = CreateRectImage(canvasGO.transform, "ArmButton", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -70f), new Vector2(160f, 64f), disarmedButtonColor);
        Button armButton = armButtonGO.AddComponent<Button>();
        Image armButtonImage = armButtonGO.GetComponent<Image>();
        armButton.targetGraphic = armButtonImage;

        GameObject armLabelGO = CreateText(armButtonGO.transform, "Label", "ARM", 28, TextAnchor.MiddleCenter, Color.white);
        RectTransform armLabelRect = armLabelGO.GetComponent<RectTransform>();
        armLabelRect.anchorMin = Vector2.zero;
        armLabelRect.anchorMax = Vector2.one;
        armLabelRect.offsetMin = Vector2.zero;
        armLabelRect.offsetMax = Vector2.zero;
        Text armLabel = armLabelGO.GetComponent<Text>();

        GameObject speedGO = CreateHudText(canvasGO.transform, "SpeedText", "SPD 000 KM/H", new Vector2(0f, 1f), new Vector2(140f, -40f));
        GameObject altGO = CreateHudText(canvasGO.transform, "AltitudeText", "ALT 0000.0 M", new Vector2(0f, 1f), new Vector2(140f, -70f));
        GameObject hdgGO = CreateHudText(canvasGO.transform, "HeadingText", "HDG 000", new Vector2(0f, 1f), new Vector2(140f, -100f));
        GameObject battGO = CreateHudText(canvasGO.transform, "BatteryText", "BAT 100%", new Vector2(1f, 1f), new Vector2(-140f, -40f));
        GameObject statusGO = CreateHudText(canvasGO.transform, "StatusText", "DISARMED", new Vector2(1f, 1f), new Vector2(-140f, -70f));

        // Jet-HUD attitude display: pitch ladder + flight path marker
        // (built earlier) plus a bank pointer arcing above the ladder.
        // Altitude/speed/heading are plain mono-font OSD text (see below)
        // rather than scrolling tapes.
        CreatePitchLadder(canvasGO.transform, controller);
        RectTransform bankPointer = CreateBankPointer(canvasGO.transform);

        // Analog-goggle OSD extras: callsign/mode + timer top-center,
        // RSSI/LQ/VTX bottom-left, cell voltage bottom-right - laid out
        // like a real Betaflight/INAV OSD.
        GameObject callsignGO = CreateOsdCenterText(canvasGO.transform, "CallsignText", "APEX-1 ACRO", 26, -30f);
        GameObject timerGO = CreateOsdCenterText(canvasGO.transform, "TimerText", "00:00", 30, -64f);

        GameObject rssiGO = CreateHudText(canvasGO.transform, "RssiText", "RSSI 100%", new Vector2(0f, 0f), new Vector2(30f, 110f));
        GameObject lqGO = CreateHudText(canvasGO.transform, "LinkQualityText", "LQ:100", new Vector2(0f, 0f), new Vector2(30f, 80f));
        CreateHudText(canvasGO.transform, "VtxText", "R:8 CH:2 5865", new Vector2(0f, 0f), new Vector2(30f, 50f));

        GameObject cellGO = CreateHudText(canvasGO.transform, "CellVoltageText", "1S 4.20V", new Vector2(1f, 0f), new Vector2(-30f, 50f));

        GameObject throttleBarBg = CreateRectImage(canvasGO.transform, "ThrottleBarBG", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(40f, 0f), new Vector2(16f, 260f), new Color(0f, 0f, 0f, 0.55f), false);
        GameObject throttleBarFillGO = CreateRectImage(throttleBarBg.transform, "Fill", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(10f, 250f), OsdGreen, false);
        Image throttleFillImg = throttleBarFillGO.GetComponent<Image>();
        throttleFillImg.type = Image.Type.Filled;
        throttleFillImg.fillMethod = Image.FillMethod.Vertical;
        throttleFillImg.fillOrigin = (int)Image.OriginVertical.Bottom;
        throttleFillImg.fillAmount = 0f;

        MobileDroneInput input = canvasGO.AddComponent<MobileDroneInput>();
        input.drone = controller;
        input.throttleYawStick = throttleStick;
        input.pitchRollStick = pitchRollStick;
        input.armButton = armButton;
        input.armButtonLabel = armLabel;
        input.armButtonImage = armButtonImage;
        input.disarmedColor = disarmedButtonColor;
        input.armedColor = armedButtonColor;

        DroneHUD hud = canvasGO.AddComponent<DroneHUD>();
        hud.drone = controller;
        hud.speedText = speedGO.GetComponent<Text>();
        hud.altitudeText = altGO.GetComponent<Text>();
        hud.headingText = hdgGO.GetComponent<Text>();
        hud.batteryText = battGO.GetComponent<Text>();
        hud.statusText = statusGO.GetComponent<Text>();
        hud.throttleBarFill = throttleFillImg;
        hud.bankPointer = bankPointer;
        hud.callsignText = callsignGO.GetComponent<Text>();
        hud.timerText = timerGO.GetComponent<Text>();
        hud.cellVoltageText = cellGO.GetComponent<Text>();

        // Fullscreen analog transmission overlay - built last so it's the
        // topmost sibling and renders over the entire HUD, OSD text
        // included, same as a real analog goggle feed. raycastTarget is
        // off so it never eats touches meant for the sticks/arm button.
        // Skipped entirely if the shader failed to import (see
        // GetAnalogOverlayMaterial) rather than risk a blank white overlay.
        Material overlayMat = GetAnalogOverlayMaterial();
        Image overlayImg = null;
        if (overlayMat != null)
        {
            GameObject overlayGO = new GameObject("AnalogOverlay");
            overlayGO.transform.SetParent(canvasGO.transform, false);
            RectTransform overlayRect = overlayGO.AddComponent<RectTransform>();
            overlayRect.anchorMin = Vector2.zero;
            overlayRect.anchorMax = Vector2.one;
            overlayRect.offsetMin = Vector2.zero;
            overlayRect.offsetMax = Vector2.zero;
            overlayImg = overlayGO.AddComponent<Image>();
            overlayImg.color = Color.white;
            overlayImg.material = overlayMat;
            overlayImg.raycastTarget = false;
        }

        AnalogSignalHUD signalHud = canvasGO.AddComponent<AnalogSignalHUD>();
        signalHud.drone = drone.transform;
        signalHud.overlay = overlayImg;
        signalHud.rssiText = rssiGO.GetComponent<Text>();
        signalHud.linkQualityText = lqGO.GetComponent<Text>();

        controller.HardImpact += signalHud.TriggerGlitchBurst;
    }

    // Fighter-HUD flight path marker ("birdie"): a small ring with two
    // wing stubs and a tail stub, in place of the old simple cross
    // reticle - the standard jet-HUD symbol for the velocity vector.
    static void CreateFlightPathMarker(Transform parent)
    {
        GameObject root = new GameObject("FlightPathMarker");
        root.transform.SetParent(parent, false);
        RectTransform rootRect = root.AddComponent<RectTransform>();
        rootRect.anchorMin = rootRect.anchorMax = new Vector2(0.5f, 0.5f);
        rootRect.pivot = new Vector2(0.5f, 0.5f);
        rootRect.anchoredPosition = Vector2.zero;
        rootRect.sizeDelta = new Vector2(40f, 40f);

        Color reticleColor = new Color(OsdGreen.r, OsdGreen.g, OsdGreen.b, 0.9f);

        CreateRingImage(root.transform, "Ring", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(20f, 20f), reticleColor, false);
        CreateRectImage(root.transform, "WingLeft", new Vector2(0.5f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-10f, 0f), new Vector2(14f, 2.5f), reticleColor, false);
        CreateRectImage(root.transform, "WingRight", new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), new Vector2(10f, 0f), new Vector2(14f, 2.5f), reticleColor, false);
        CreateRectImage(root.transform, "Tail", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 1f), new Vector2(0f, -10f), new Vector2(2.5f, 10f), reticleColor, false);
    }

    // Fighter-HUD pitch ladder: a fixed set of rungs (0 = horizon, plus
    // climb/dive attitude references) whose runtime translation/rotation
    // is driven by HudPitchLadder from the drone's pitch/roll.
    static void CreatePitchLadder(Transform parent, DroneController controller)
    {
        GameObject root = new GameObject("PitchLadderRoot");
        root.transform.SetParent(parent, false);
        RectTransform rootRect = root.AddComponent<RectTransform>();
        rootRect.anchorMin = rootRect.anchorMax = new Vector2(0.5f, 0.5f);
        rootRect.pivot = new Vector2(0.5f, 0.5f);
        rootRect.anchoredPosition = Vector2.zero;
        rootRect.sizeDelta = Vector2.zero;

        HudPitchLadder ladder = root.AddComponent<HudPitchLadder>();
        ladder.drone = controller;
        ladder.root = rootRect;
        ladder.pixelsPerDegree = 3f;

        float[] angles = { 30f, 20f, 10f, 0f, -10f, -20f, -30f };
        var rungs = new HudPitchLadder.Rung[angles.Length];
        for (int i = 0; i < angles.Length; i++)
        {
            float a = angles[i];
            bool isHorizon = Mathf.Approximately(a, 0f);
            float width = isHorizon ? 260f : 120f;
            GameObject rungGO = CreateRectImage(root.transform, isHorizon ? "Horizon" : $"Rung{a}", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(width, isHorizon ? 3f : 2f), OsdGreen, false);

            if (!isHorizon)
            {
                GameObject labelGO = CreateText(rungGO.transform, "Label", Mathf.Abs(a).ToString("0"), 18, TextAnchor.MiddleCenter, OsdGreen);
                RectTransform labelRect = labelGO.GetComponent<RectTransform>();
                labelRect.anchorMin = labelRect.anchorMax = new Vector2(1f, 0.5f);
                labelRect.pivot = new Vector2(0f, 0.5f);
                labelRect.anchoredPosition = new Vector2(8f, 0f);
                labelRect.sizeDelta = new Vector2(36f, 24f);
            }

            rungs[i] = new HudPitchLadder.Rung { angle = a, rect = rungGO.GetComponent<RectTransform>() };
        }
        ladder.rungs = rungs;
    }

    // Fighter-HUD bank-angle scale: fixed reference ticks at +/-30/+/-60
    // degrees baked in at build time (rotated once, never touched again),
    // plus a single pointer that DroneHUD rotates each frame from roll.
    // Ticks and pointer both sit at the same radius along their own
    // root's local +Y, so no runtime trig is needed anywhere.
    static RectTransform CreateBankPointer(Transform parent)
    {
        Color pointerColor = new Color(OsdGreen.r, OsdGreen.g, OsdGreen.b, 0.85f);
        Color tickColor = new Color(OsdGreen.r, OsdGreen.g, OsdGreen.b, 0.5f);
        const float radius = 130f;

        foreach (float angle in new[] { -60f, -30f, 30f, 60f })
        {
            GameObject tickRoot = new GameObject($"BankTick{angle}");
            tickRoot.transform.SetParent(parent, false);
            RectTransform tickRootRect = tickRoot.AddComponent<RectTransform>();
            tickRootRect.anchorMin = tickRootRect.anchorMax = new Vector2(0.5f, 0.5f);
            tickRootRect.pivot = new Vector2(0.5f, 0.5f);
            tickRootRect.anchoredPosition = Vector2.zero;
            tickRootRect.sizeDelta = Vector2.zero;
            tickRootRect.localRotation = Quaternion.Euler(0f, 0f, -angle);
            CreateRectImage(tickRootRect, "Tick", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0f), new Vector2(0f, radius), new Vector2(2f, 10f), tickColor, false);
        }

        GameObject pointerRootGO = new GameObject("BankPointerRoot");
        pointerRootGO.transform.SetParent(parent, false);
        RectTransform pointerRootRect = pointerRootGO.AddComponent<RectTransform>();
        pointerRootRect.anchorMin = pointerRootRect.anchorMax = new Vector2(0.5f, 0.5f);
        pointerRootRect.pivot = new Vector2(0.5f, 0.5f);
        pointerRootRect.anchoredPosition = Vector2.zero;
        pointerRootRect.sizeDelta = Vector2.zero;
        CreateRectImage(pointerRootGO.transform, "Pointer", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0f), new Vector2(0f, radius), new Vector2(3f, 14f), pointerColor, false);

        return pointerRootRect;
    }

    static Joystick CreateJoystick(Transform parent, string name, Vector2 anchor, Vector2 anchoredPos, float diameter)
    {
        GameObject bg = CreateCircleImage(parent, name, anchor, new Vector2(0.5f, 0.5f), anchoredPos, new Vector2(diameter, diameter), new Color(0f, 0f, 0f, 0.22f));
        BuildJoystickReticle(bg.transform, diameter);
        GameObject handle = BuildJoystickHandle(bg.transform, diameter);

        Joystick joystick = bg.AddComponent<Joystick>();
        joystick.background = bg.GetComponent<RectTransform>();
        joystick.handle = handle.GetComponent<RectTransform>();
        return joystick;
    }

    // HUD-style reticle ring for a joystick's background: a thin green
    // outline plus four short tick stubs at the cardinal points, in
    // place of the old plain filled circle.
    static void BuildJoystickReticle(Transform bg, float diameter)
    {
        Color ring = new Color(OsdGreen.r, OsdGreen.g, OsdGreen.b, 0.55f);
        CreateRingImage(bg, "Ring", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(diameter, diameter), ring);

        float tickLen = diameter * 0.1f;
        float r = diameter * 0.5f;
        CreateRectImage(bg, "TickN", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, r - tickLen * 0.5f), new Vector2(2f, tickLen), ring);
        CreateRectImage(bg, "TickS", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -(r - tickLen * 0.5f)), new Vector2(2f, tickLen), ring);
        CreateRectImage(bg, "TickE", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(r - tickLen * 0.5f, 0f), new Vector2(tickLen, 2f), ring);
        CreateRectImage(bg, "TickW", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-(r - tickLen * 0.5f), 0f), new Vector2(tickLen, 2f), ring);
    }

    // HUD-style joystick handle: a small solid green dot with a thin
    // white ring around it, instead of the old plain filled circle.
    static GameObject BuildJoystickHandle(Transform bg, float diameter)
    {
        GameObject handle = CreateCircleImage(bg, "Handle", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(diameter * 0.22f, diameter * 0.22f), new Color(OsdGreen.r, OsdGreen.g, OsdGreen.b, 0.9f));
        CreateRingImage(handle.transform, "Outline", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(diameter * 0.24f, diameter * 0.24f), new Color(1f, 1f, 1f, 0.7f));
        return handle;
    }

    // Floating joystick: the component sits on an invisible zone covering
    // the right half of the screen, and the visible stick spawns wherever
    // the player first touches within that zone (see Joystick.dynamicOrigin).
    static Joystick CreateDynamicJoystick(Transform parent, string name, float diameter)
    {
        GameObject zone = new GameObject(name + "Zone");
        zone.transform.SetParent(parent, false);
        RectTransform zoneRect = zone.AddComponent<RectTransform>();
        zoneRect.anchorMin = new Vector2(0.5f, 0f);
        zoneRect.anchorMax = new Vector2(1f, 1f);
        zoneRect.offsetMin = Vector2.zero;
        zoneRect.offsetMax = Vector2.zero;
        Image zoneImg = zone.AddComponent<Image>();
        zoneImg.color = new Color(0f, 0f, 0f, 0f);
        zoneImg.raycastTarget = true;

        GameObject bg = CreateCircleImage(zone.transform, "Background", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(diameter, diameter), new Color(0f, 0f, 0f, 0.22f));
        BuildJoystickReticle(bg.transform, diameter);
        GameObject handle = BuildJoystickHandle(bg.transform, diameter);

        Joystick joystick = zone.AddComponent<Joystick>();
        joystick.background = bg.GetComponent<RectTransform>();
        joystick.handle = handle.GetComponent<RectTransform>();
        joystick.dynamicOrigin = true;
        joystick.visibilityGroup = bg.AddComponent<CanvasGroup>();
        // Home spot roughly where the stick used to sit as a fixed
        // element: near the bottom-right corner of the right half zone
        // (zone is 960x1080 in the 1920x1080 reference resolution).
        joystick.defaultPosition = new Vector2(260f, -350f);
        return joystick;
    }

    // raycastTarget defaults to true so existing interactive call sites
    // (joystick backgrounds/zones, the arm button) are unaffected; purely
    // decorative HUD graphics (ladder rungs, bank pointer, flight path
    // marker, throttle bar...) pass false explicitly so they can never
    // sit on top of and silently eat a touch meant for something else.
    static GameObject CreateRectImage(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 anchoredPos, Vector2 size, Color color, bool raycastTarget = true)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rect = go.AddComponent<RectTransform>();
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.anchoredPosition = anchoredPos;
        rect.sizeDelta = size;
        Image img = go.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = raycastTarget;
        return go;
    }

    static GameObject CreateCircleImage(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 anchoredPos, Vector2 size, Color color, bool raycastTarget = true)
    {
        GameObject go = CreateRectImage(parent, name, anchor, pivot, anchoredPos, size, color, raycastTarget);
        go.GetComponent<Image>().sprite = GetCircleSprite();
        return go;
    }

    static GameObject CreateRingImage(Transform parent, string name, Vector2 anchor, Vector2 pivot, Vector2 anchoredPos, Vector2 size, Color color, bool raycastTarget = true)
    {
        GameObject go = CreateRectImage(parent, name, anchor, pivot, anchoredPos, size, color, raycastTarget);
        go.GetComponent<Image>().sprite = GetRingSprite();
        return go;
    }

    static GameObject CreateText(Transform parent, string name, string content, int fontSize, TextAnchor alignment, Color color)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<RectTransform>();
        Text text = go.AddComponent<Text>();
        text.font = GetOsdFont();
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = color;
        text.text = content;
        // OSD/HUD text is purely informational everywhere it's used (even
        // on the arm button, whose clickable target is its background
        // Image) - never a raycast target, so it can never sit on top of
        // and silently eat clicks meant for something underneath it.
        text.raycastTarget = false;

        // Black outline is the classic analog-goggle OSD readability trick
        // - keeps the text legible over any background without a panel.
        Outline outline = go.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
        outline.effectDistance = new Vector2(1.5f, -1.5f);

        return go;
    }

    static GameObject CreateHudText(Transform parent, string name, string content, Vector2 anchor, Vector2 anchoredPos)
    {
        TextAnchor alignment = anchor.x < 0.5f ? TextAnchor.UpperLeft : TextAnchor.UpperRight;
        GameObject go = CreateText(parent, name, content, 30, alignment, OsdGreen);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = anchor;
        rect.anchoredPosition = anchoredPos;
        rect.sizeDelta = new Vector2(280f, 40f);
        return go;
    }

    // Top-center OSD line (callsign, timer) - anchored/pivoted at
    // top-center so it stays centered regardless of screen width.
    static GameObject CreateOsdCenterText(Transform parent, string name, string content, int fontSize, float anchoredY)
    {
        GameObject go = CreateText(parent, name, content, fontSize, TextAnchor.UpperCenter, OsdGreen);
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(0f, anchoredY);
        rect.sizeDelta = new Vector2(420f, 40f);
        return go;
    }

    static Font osdFontCache;

    // Unity's built-in font. An earlier version of this tried to bake a
    // monospace OS font (Consolas/Menlo/...) into a project asset via
    // Font.CreateDynamicFontFromOSFont + AssetDatabase.CreateAsset, but
    // that combination doesn't reliably persist a working font - the
    // saved asset came back with no material/texture/character data
    // (m_DefaultMaterial: {fileID: 0}), so every Text using it rendered
    // nothing. LegacyRuntime.ttf is guaranteed to work; it just isn't
    // monospace, so the zero-padded OSD numbers won't line up in a
    // perfect grid.
    static Font GetOsdFont()
    {
        if (osdFontCache != null) return osdFontCache;
        osdFontCache = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        return osdFontCache;
    }

    static Material analogOverlayMatCache;

    // Material for the fullscreen scanline/static/tearing overlay
    // (Assets/Shaders/AnalogFpvOverlay.shader). AssetDatabase.Refresh in
    // Build() ensures the shader is imported before Shader.Find here even
    // on a first run right after the .shader file was added.
    static Material GetAnalogOverlayMaterial()
    {
        if (analogOverlayMatCache != null) return analogOverlayMatCache;

        string path = $"{MaterialsFolder}/AnalogFpvOverlay.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        Shader shader = Shader.Find("FPV/AnalogOverlay");
        if (shader == null)
        {
            Debug.LogWarning("DroneSceneBuilder: FPV/AnalogOverlay shader not found - analog overlay will be skipped. Re-run Build Scene after Unity finishes importing Assets/Shaders/AnalogFpvOverlay.shader.");
            return null;
        }

        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        else if (mat.shader != shader)
        {
            mat.shader = shader;
        }

        analogOverlayMatCache = mat;
        return mat;
    }

    static Sprite circleSpriteCache;

    static Sprite GetCircleSprite()
    {
        if (circleSpriteCache != null) return circleSpriteCache;

        string path = $"{TexturesFolder}/CircleSprite.png";
        Sprite existing = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (existing != null)
        {
            circleSpriteCache = existing;
            return existing;
        }

        const int size = 128;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Vector2 center = new Vector2(size / 2f, size / 2f);
        float radius = size / 2f - 2f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dist = Vector2.Distance(new Vector2(x, y), center);
                float alpha = Mathf.Clamp01((radius - dist) * 0.5f + 0.5f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);

        TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.SaveAndReimport();

        circleSpriteCache = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        return circleSpriteCache;
    }

    static Sprite ringSpriteCache;

    // Thin stroked-circle sprite for HUD-style reticles (joysticks,
    // flight path marker) - a hollow ring instead of a filled dot.
    static Sprite GetRingSprite()
    {
        if (ringSpriteCache != null) return ringSpriteCache;

        string path = $"{TexturesFolder}/RingSprite.png";
        Sprite existing = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (existing != null)
        {
            ringSpriteCache = existing;
            return existing;
        }

        const int size = 128;
        const float thickness = 6f;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Vector2 center = new Vector2(size / 2f, size / 2f);
        float radius = size / 2f - 3f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dist = Vector2.Distance(new Vector2(x, y), center);
                float ringDist = Mathf.Abs(dist - radius);
                float alpha = Mathf.Clamp01((thickness * 0.5f - ringDist) + 0.5f);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);

        TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.SaveAndReimport();

        ringSpriteCache = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        return ringSpriteCache;
    }

    static Texture2D redStarTextureCache;

    // Soviet/Russian five-pointed star roundel, rasterized from an actual
    // 10-vertex star polygon (not a Sprite like the HUD circle/ring above,
    // since this is painted onto a 3D world quad via a material's
    // _BaseMap rather than a Canvas Image).
    static Texture2D GetRedStarTexture()
    {
        if (redStarTextureCache != null) return redStarTextureCache;

        string path = $"{TexturesFolder}/RedStarDecal.png";
        Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (existing != null)
        {
            redStarTextureCache = existing;
            return existing;
        }

        const int size = 128;
        Vector2 center = new Vector2(size / 2f, size / 2f);
        const float outerRadius = 56f;
        const float innerRadius = outerRadius * 0.382f; // classic 5-point star ratio

        Vector2[] star = new Vector2[10];
        for (int i = 0; i < 10; i++)
        {
            float angle = -Mathf.PI / 2f + i * Mathf.PI / 5f;
            float r = (i % 2 == 0) ? outerRadius : innerRadius;
            star[i] = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * r;
        }

        Color starColor = new Color(0.75f, 0.05f, 0.05f);
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                bool inside = PointInPolygon(p, star);
                float edgeDist = DistToPolygonEdge(p, star);
                float coverage = inside ? Mathf.Clamp01(edgeDist * 0.5f + 0.5f) : Mathf.Clamp01(0.5f - edgeDist * 0.5f);
                tex.SetPixel(x, y, new Color(starColor.r, starColor.g, starColor.b, coverage));
            }
        }
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path);

        TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Default;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = true;
        importer.SaveAndReimport();

        redStarTextureCache = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        return redStarTextureCache;
    }

    static bool PointInPolygon(Vector2 p, Vector2[] poly)
    {
        bool inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
        {
            Vector2 a = poly[i], b = poly[j];
            bool crosses = (a.y > p.y) != (b.y > p.y);
            if (crosses)
            {
                float xIntersect = a.x + (p.y - a.y) / (b.y - a.y) * (b.x - a.x);
                if (p.x < xIntersect) inside = !inside;
            }
        }
        return inside;
    }

    static float DistToPolygonEdge(Vector2 p, Vector2[] poly)
    {
        float minDist = float.MaxValue;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            minDist = Mathf.Min(minDist, DistToSegment(p, poly[j], poly[i]));
        return minDist;
    }
}
