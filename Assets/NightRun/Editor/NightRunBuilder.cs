using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace NightRun.Editor
{
    public static class NightRunBuilder
    {
        const string Root = "Assets/NightRun";
        static Material spark, trail;

        [MenuItem("Night Run/Build performance scene")]
        public static void Build()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play mode before rebuilding.");
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty)
                throw new InvalidOperationException("Save the current scene before building the performance scene.");
            if (UniversalRenderPipeline.asset == null) throw new InvalidOperationException("URP is required.");
            var previousShow = UnityEngine.Object.FindFirstObjectByType<NightRunShow>();
            var previousBgm = previousShow ? previousShow.bgm : null;
            var previousBeatMap = previousShow ? previousShow.beatMap : null;
            foreach (string folder in new[] {"Materials", "Prefabs", "Scenes", "Settings"}) Directory.CreateDirectory(Root + "/" + folder);
            AssetDatabase.Refresh();
            spark = ParticleMaterial("Spark", "Fireworks - Glow - TEX.png", 3.5f);
            trail = ParticleMaterial("Trail", "Fireworks - Trail - TEX.png", 2.5f);
            var variants = new ParticleSystem[4];
            for (int i = 0; i < variants.Length; i++) variants[i] = CreateFirework(i);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.025f, .035f, .075f);
            RenderSettings.fog = false;
            var camera = new GameObject("Main Camera").AddComponent<Camera>();
            camera.tag = "MainCamera";
            camera.transform.position = new Vector3(0, 15, -78);
            camera.transform.LookAt(new Vector3(0, 25, 12));
            camera.fieldOfView = 52;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.025f, .035f, .075f);
            camera.farClipPlane = 600;
            camera.allowHDR = true;
            camera.gameObject.AddComponent<AudioListener>();
            var cameraData = camera.GetUniversalAdditionalCameraData();
            cameraData.renderPostProcessing = true;
            cameraData.volumeLayerMask = 1;
            UniversalRenderPipeline.asset.supportsHDR = true;
            EditorUtility.SetDirty(UniversalRenderPipeline.asset);

            var volume = new GameObject("Night atmosphere - Bloom").AddComponent<Volume>();
            volume.isGlobal = true;
            string profilePath = Root + "/Settings/NightAtmosphere.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
            if (!profile) { profile = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(profile, profilePath); }
            foreach (var old in profile.components) if (old) UnityEngine.Object.DestroyImmediate(old, true);
            profile.components.Clear();
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.value = .8f; bloom.intensity.value = .85f; bloom.scatter.value = .65f;
            var tone = profile.Add<Tonemapping>(true); tone.mode.value = TonemappingMode.Neutral;
            var vignette = profile.Add<Vignette>(true); vignette.intensity.value = .18f; vignette.smoothness.value = .6f;
            profile.Add<ColorAdjustments>(true).postExposure.value = 0;
            foreach (var component in profile.components) AssetDatabase.AddObjectToAsset(component, profile);
            EditorUtility.SetDirty(profile);
            volume.sharedProfile = profile;

            CreateBackdrop();
            var light = new GameObject("Firework wash").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(35, -30, 0);
            light.color = new Color(.4f, .5f, 1);
            light.intensity = .08f;

            var show = new GameObject("Night Run - Show Director").AddComponent<NightRunShow>();
            show.bgm = previousBgm;
            show.beatMap = previousBeatMap;
            show.fireworks = variants;
            show.showCamera = camera;
            show.stageLight = light;
            show.atmosphere = volume;
            show.music = show.gameObject.AddComponent<AudioSource>();
            show.music.playOnAwake = false;
            show.music.loop = false;
            show.music.volume = .8f;
            show.music.spatialBlend = 0;
            show.explosions = Enumerable.Range(1,4).Select(i => AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "/Audio/FireworksExp" + i + ".wav")).ToArray();
            show.phases = new[]
            {
                Phase("01 - First light", 0, 3.4f, 1, 0, "55DEFF", true),
                Phase("02 - Running pulse", 16, 2.1f, 1, 0, "EA76BE", true),
                Phase("03 - Gathering speed", 43, 1.5f, 2, 1, "AA8AFF", true),
                Phase("04 - Open sky", 59, 1.6f, 3, 0, "FF78C8", false),
                Phase("05 - Crossing lights", 86, 2.2f, 2, 1, "62DAFF", true),
                Phase("06 - Rising again", 116, 1.5f, 2, 3, "CB92FF", true),
                Phase("07 - Silver breath", 143, 4.2f, 1, 2, "92B4F4", false),
                Phase("08 - Momentum", 166, 1.7f, 2, 0, "F48ACA", true),
                Phase("09 - Golden horizon", 191, 1.7f, 3, 3, "FFD391", true),
                Phase("10 - Last sprint", 222, 1.6f, 4, 0, "FFE8BD", false),
                Phase("11 - Afterglow", 247, 3.4f, 1, 2, "FFC36D", false)
            };
            // These are editable draft cues, not claimed to be measured from the YouTube recording.
            show.accents = new[] {new FireworkCue {explosionTime=59, position=new Vector3(0,0,22), style=3, color=Color.white, size=1.3f}};
            EditorSceneManager.SaveScene(scene, Root + "/Scenes/NightRun.unity");
            var builds = EditorBuildSettings.scenes.Where(s => s.path != scene.path).ToList();
            builds.Insert(0, new EditorBuildSettingsScene(scene.path, true));
            EditorBuildSettings.scenes = builds.ToArray();
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = show.gameObject;
            Debug.Log("Night Run created. Draft timeline: supply the local BGM and tune phase times before final submission.");
        }

        static ShowPhase Phase(string name, float start, float interval, int lanes, int style, string color, bool sweep)
        {
            ColorUtility.TryParseHtmlString("#" + color, out var c);
            return new ShowPhase {name=name, startTime=start, interval=interval, lanes=lanes, style=style, color=c, sweep=sweep};
        }

        static Material ParticleMaterial(string name, string texture, float intensity)
        {
            var material = new Material(Shader.Find("NightRun/Spark"));
            material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Reference/Textures/" + texture);
            material.SetFloat("_Intensity", intensity);
            SaveAsset(material, Root + "/Materials/" + name + ".mat");
            return AssetDatabase.LoadAssetAtPath<Material>(Root + "/Materials/" + name + ".mat");
        }

        static void SaveAsset(UnityEngine.Object obj, string path)
        {
            var existing = AssetDatabase.LoadMainAssetAtPath(path);
            if (existing) { EditorUtility.CopySerialized(obj, existing); UnityEngine.Object.DestroyImmediate(obj); EditorUtility.SetDirty(existing); }
            else AssetDatabase.CreateAsset(obj, path);
        }

        static ParticleSystem CreateFirework(int style)
        {
            string[] names = {"Peony", "Halo", "Willow", "Stardust"};
            string sourcePath = Root + "/Reference/FX/FX_Fireworks_" + (style == 3 ? "08" : "01") + ".prefab";
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
            if (!source) throw new InvalidOperationException("Missing example prefab: " + sourcePath);
            var sourceExplosion = source.GetComponentsInChildren<ParticleSystem>(true).First(p => p.name == "Explosion");
            var go = new GameObject("NR_" + names[style]);
            var launch = go.AddComponent<ParticleSystem>();
            // Retain the teaching example's serialized particle setup, then specialize for timed, single shots.
            EditorUtility.CopySerialized(source.GetComponent<ParticleSystem>(), launch);
            Configure(launch, 1.4f, 29, .19f, .85f);
            var shape = launch.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Cone; shape.angle = 0; shape.radius = .02f;
            SetBurst(launch, 1);
            SetTrail(launch, .4f, .4f);
            var explosion = new GameObject("Explosion").AddComponent<ParticleSystem>();
            explosion.transform.SetParent(go.transform, false);
            explosion.transform.localRotation = Quaternion.Euler(90,0,0);
            EditorUtility.CopySerialized(sourceExplosion, explosion);
            Configure(explosion, style == 2 ? 4.8f : 3.2f, style == 2 ? 7 : 11, .3f, style == 2 ? .65f : .16f);
            SetBurst(explosion, (short)(style == 3 ? 150 : 110));
            shape = explosion.shape; shape.enabled = true;
            shape.shapeType = style == 1 ? ParticleSystemShapeType.Circle : ParticleSystemShapeType.Sphere;
            shape.radius = .15f; shape.radiusThickness = 1;
            var limit = explosion.limitVelocityOverLifetime; limit.enabled = true; limit.limit = 7f; limit.dampen = .08f;
            SetTrail(explosion, style == 2 ? 1.5f : .65f, style == 2 ? 1.2f : .9f);
            var subs = launch.subEmitters;
            subs.enabled = true;
            // Both systems receive the cue color explicitly. Inheriting the launch's
            // color at Death would inherit its fully faded alpha and hide the explosion.
            subs.AddSubEmitter(explosion, ParticleSystemSubEmitterType.Death, ParticleSystemSubEmitterProperties.InheritNothing);
            if (style == 3)
            {
                var glow = new GameObject("Afterglow").AddComponent<ParticleSystem>();
                glow.transform.SetParent(explosion.transform, false);
                Configure(glow, .65f, .5f, .09f, .15f);
                SetBurst(glow, 2);
                var es = explosion.subEmitters;
                es.enabled = true;
                es.AddSubEmitter(glow, ParticleSystemSubEmitterType.Death, ParticleSystemSubEmitterProperties.InheritNothing);
            }
            go.transform.rotation = Quaternion.Euler(-90,0,0);
            var saved = PrefabUtility.SaveAsPrefabAsset(go, Root + "/Prefabs/NR_" + names[style] + ".prefab");
            UnityEngine.Object.DestroyImmediate(go);
            return saved.GetComponent<ParticleSystem>();
        }

        static void Configure(ParticleSystem ps, float life, float speed, float size, float gravity)
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false; main.playOnAwake = false; main.duration = 1;
            main.startDelay = 0; main.startLifetime = life; main.startSpeed = speed;
            main.startSize3D = false; main.startSize = size; main.startColor = Color.white;
            main.gravityModifier = gravity; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 1000; main.stopAction = ParticleSystemStopAction.None;
            main.simulationSpeed = 1; main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var sub = ps.subEmitters;
            for(int i=sub.subEmittersCount-1;i>=0;i--) sub.RemoveSubEmitter(i);
            sub.enabled = false;
            var trigger = ps.trigger; trigger.enabled = false;
            var collision = ps.collision; collision.enabled = false;
            var velocity = ps.velocityOverLifetime; velocity.enabled = false;
            var force = ps.forceOverLifetime; force.enabled = false;
            var noise = ps.noise; noise.enabled = false;
            var tex = ps.textureSheetAnimation; tex.enabled = false;
            var lights = ps.lights; lights.enabled = false;
            var limit = ps.limitVelocityOverLifetime; limit.enabled = false;
            var bySpeed = ps.sizeBySpeed; bySpeed.enabled = false;
            var colorSpeed = ps.colorBySpeed; colorSpeed.enabled = false;
            var color = ps.colorOverLifetime; color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] {new GradientColorKey(Color.white,0), new GradientColorKey(new Color(.9f,.8f,.7f),1)}, new[] {new GradientAlphaKey(1,0),new GradientAlphaKey(.9f,.5f),new GradientAlphaKey(0,1)});
            color.color = gradient;
            var sol = ps.sizeOverLifetime; sol.enabled = true; sol.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0,1,1,.15f));
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = spark; renderer.trailMaterial = trail;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.maxParticleSize = .1f;
        }

        static void SetBurst(ParticleSystem ps, short count)
        {
            var em = ps.emission; em.enabled = true; em.rateOverTime = 0; em.rateOverDistance = 0;
            em.SetBursts(new[] {new ParticleSystem.Burst(0,count)});
        }

        static void SetTrail(ParticleSystem ps, float life, float width)
        {
            var tr = ps.trails; tr.enabled = true; tr.mode = ParticleSystemTrailMode.PerParticle;
            tr.ratio = 1; tr.lifetime = life; tr.minVertexDistance = .12f; tr.worldSpace = true;
            tr.dieWithParticles = true; tr.sizeAffectsLifetime = false; tr.inheritParticleColor = true;
            tr.widthOverTrail = new ParticleSystem.MinMaxCurve(width, AnimationCurve.Linear(0,1,1,0));
        }

        static Material Solid(string name, Color color)
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mat.color = color;
            SaveAsset(mat, Root + "/Materials/" + name + ".mat");
            return AssetDatabase.LoadAssetAtPath<Material>(Root + "/Materials/" + name + ".mat");
        }

        static void Box(string name, Vector3 position, Vector3 scale, Material mat, Transform parent)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name; go.transform.SetParent(parent); go.transform.position = position; go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
        }

        static void CreateBackdrop()
        {
            var environment = new GameObject("Waterfront - Night skyline").transform;
            var silhouette = Solid("Skyline", new Color(.012f,.021f,.047f));
            var water = Solid("Water", new Color(.017f,.031f,.064f));
            var warm = Solid("Window amber", new Color(.55f,.29f,.11f));
            var blue = Solid("Horizon blue", new Color(.04f,.12f,.21f));
            // The far and side edges meet the shoreline rather than extending behind it.
            Box("Still water",new Vector3(0,-1,-14), new Vector3(240,1,192),water,environment);
            // Water top is y=-0.5; the shoreline reaches y=-1.5 for a one-unit overlap.
            Box("Continuous shoreline silhouette",new Vector3(0,.75f,82),new Vector3(240,4.5f,1),silhouette,environment);
            var random = new System.Random(417);
            for (int i=0;i<45;i++)
            {
                float x = (i-22)*5f, h = 3 + (float)random.NextDouble()*8;
                Box("Distant building " + i,new Vector3(x,h*.5f,85),new Vector3(3.8f,h,4),silhouette,environment);
                for(int w=0;w<3;w++)
                    if(random.NextDouble()>.3) Box("Window",new Vector3(x-1+w, h*.55f,82.95f), new Vector3(.15f,.25f,.1f),warm,environment);
            }
            for(int i=0;i<28;i++)
            {
                float x = -90 + (float)random.NextDouble()*180;
                Box("Water shimmer",new Vector3(x,-.42f,random.Next(8,70)),new Vector3((float)random.NextDouble()*5+.5f,.02f,.07f),blue,environment);
            }
            var stars = new GameObject("Distant stars").AddComponent<ParticleSystem>();
            stars.transform.SetParent(environment);
            var main = stars.main; main.loop = true; main.startLifetime = 10000; main.startSpeed = 0; main.startSize = .13f; main.maxParticles = 180;
            main.startColor = new Color(.4f,.53f,.8f,.65f);
            var emission = stars.emission; emission.rateOverTime = 0; emission.SetBursts(new[]{new ParticleSystem.Burst(0, (short)150)});
            var shape = stars.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(260,100,1);
            stars.transform.position = new Vector3(0,62,180);
            stars.GetComponent<ParticleSystemRenderer>().sharedMaterial = spark;
        }

        [MenuItem("Night Run/Assign selected AudioClip as BGM")]
        public static void AssignSelectedMusic()
        {
            var clip = Selection.activeObject as AudioClip;
            var show = UnityEngine.Object.FindFirstObjectByType<NightRunShow>();
            if (!clip || !show) { Debug.LogWarning("Select a local AudioClip with the NightRun scene open."); return; }
            Undo.RecordObject(show, "Assign Night Run BGM");
            show.bgm = clip;
            EditorUtility.SetDirty(show);
            EditorSceneManager.MarkSceneDirty(show.gameObject.scene);
            EditorSceneManager.SaveScene(show.gameObject.scene);
        }

        [MenuItem("Night Run/Playback/Restart")]
        public static void Restart() { var show=UnityEngine.Object.FindFirstObjectByType<NightRunShow>(); if(EditorApplication.isPlaying && show) show.Begin(); }
        [MenuItem("Night Run/Playback/Pause or resume")]
        public static void Pause() { var show=UnityEngine.Object.FindFirstObjectByType<NightRunShow>(); if(EditorApplication.isPlaying && show) show.TogglePause(); }
        [MenuItem("Night Run/Playback/Preview finale")]
        public static void Finale() { var show=UnityEngine.Object.FindFirstObjectByType<NightRunShow>(); if(EditorApplication.isPlaying && show) show.Begin(show.Duration-40); }

        public static string Validate()
        {
            var show = UnityEngine.Object.FindFirstObjectByType<NightRunShow>();
            if (!show || show.fireworks.Length != 4) throw new Exception("Missing show or variants.");
            foreach (var prefab in show.fireworks)
            {
                if (!prefab || prefab.main.loop || prefab.subEmitters.subEmittersCount == 0) throw new Exception("Invalid launch prefab.");
                foreach(var ps in prefab.GetComponentsInChildren<ParticleSystem>(true))
                {
                    if (!ps.GetComponent<ParticleSystemRenderer>().sharedMaterial) throw new Exception("Missing material.");
                    if (ps.main.simulationSpace != ParticleSystemSimulationSpace.World) throw new Exception("Expected World space.");
                }
            }
            show.BuildCues();
            return "PASS: 4 single-shot prefabs, Death sub emitters, World space, materials and cue generation. BGM=" + (show.bgm ? show.bgm.name : "MISSING (silent draft)");
        }
    }
}
