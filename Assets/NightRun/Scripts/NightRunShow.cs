// Adapted from princeodsClasses/HandsOnPractice FireworksController.cs:
// timestamped Phase data and prefab playback, extended with audio-clock cues.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace NightRun
{
    [Serializable]
    public class ShowPhase
    {
        public string name;
        [Min(0)] public float startTime;
        [Min(.25f)] public float interval = 2;
        [Range(1, 5)] public int lanes = 1;
        [Range(0, 3)] public int style;
        public Color color = Color.cyan;
        public bool sweep;
    }

    [Serializable]
    public class FireworkCue
    {
        public float explosionTime;
        public Vector3 position;
        public int style;
        public Color color;
        [Range(.5f, 1.5f)] public float size = 1;
        public float height = 30;
        public float flightTime;
        public float drift;
        public uint seed = 1;
        public string pattern;
    }

    public class NightRunShow : MonoBehaviour
    {
        public AudioSource music;
        public AudioClip bgm;
        public MusicBeatMap beatMap;
        public int choreographySeed = 417;
        [Range(-.15f,.15f)] public float musicTimingOffset;
        public AudioClip[] explosions;
        public ParticleSystem[] fireworks;
        public Camera showCamera;
        public Light stageLight;
        public Volume atmosphere;
        [Tooltip("Draft timing until the actual local music file has been supplied.")]
        public float draftDuration = 261;
        public float launchLifetime = 1.4f;
        [Range(0, .5f)] public float sfxVolume = .1f;
        public ShowPhase[] phases;
        public FireworkCue[] accents = Array.Empty<FireworkCue>();
        public bool autoPlay = true;
        [Min(0)] public float previewStart;
        public bool IsPlaying { get; private set; }
        public bool IsPaused { get; private set; }
        public float Playhead { get; private set; }
        public int FiredCount { get; private set; }
        public int ActiveCount => active.Count;
        public float Duration => bgm != null ? bgm.length : draftDuration;
        public bool HasMusic => bgm != null;
        public IReadOnlyList<FireworkCue> Cues => cues;
        public float MaxLaunchCorrection { get; private set; }
        public float AudioClockDelta { get; private set; }
        public int ObservedExplosions { get; private set; }
        public float MaxExplosionError { get; private set; }
        public float MeanExplosionError => ObservedExplosions>0?totalExplosionError/ObservedExplosions:0;
        public float MaxPresentationDelay { get; private set; }

        readonly List<FireworkCue> cues = new List<FireworkCue>();
        readonly List<ParticleSystem> active = new List<ParticleSystem>();
        readonly List<float> pendingSounds = new List<float>();
        readonly List<Vector3> soundPositions = new List<Vector3>();
        readonly List<Color> soundColors = new List<Color>();
        WaterReflection waterReflection;
        readonly Queue<ParticleSystem>[] pools = {new Queue<ParticleSystem>(), new Queue<ParticleSystem>(), new Queue<ParticleSystem>(), new Queue<ParticleSystem>()};
        readonly Dictionary<ParticleSystem, int> styles = new Dictionary<ParticleSystem, int>();
        readonly List<AudioSource> soundSources = new List<AudioSource>();
        readonly List<ParticleSystem> pausedSystems = new List<ParticleSystem>();
        readonly Dictionary<ParticleSystem,float> explosionTargets = new Dictionary<ParticleSystem,float>();
        readonly Dictionary<ParticleSystem,float> simulationTimes = new Dictionary<ParticleSystem,float>();
        readonly Dictionary<ParticleSystem,float> retirementTimes = new Dictionary<ParticleSystem,float>();
        readonly Dictionary<ParticleSystem,float> seamFadeOrigins = new Dictionary<ParticleSystem,float>();
        MaterialPropertyBlock seamFadeBlock;
        static readonly int ShowFadeId = Shader.PropertyToID("_ShowFade");
        readonly ParticleSystem.Particle[] observedParticles = new ParticleSystem.Particle[1000];
        float totalExplosionError;
        double origin;
        float startOffset;
        int nextCue;
        float flash;
        ColorAdjustments fade;

        void Start()
        {
            Application.runInBackground = true;
            waterReflection = GetComponent<WaterReflection>();
            if (atmosphere) atmosphere.profile.TryGet(out fade);
            for (int i = 0; i < 12; i++)
            {
                var source = new GameObject("Explosion audio " + i).AddComponent<AudioSource>();
                source.transform.SetParent(transform);
                source.playOnAwake = false;
                source.spatialBlend = .6f;
                source.minDistance = 25;
                source.maxDistance = 180;
                source.rolloffMode = AudioRolloffMode.Linear;
                soundSources.Add(source);
            }
            if (autoPlay) Begin(previewStart);
        }

        // Short, explicit drafts are edited in the Inspector once the recording is available.
        public void BuildCues()
        {
            cues.Clear();
            if (beatMap && beatMap.clip == bgm && beatMap.beats != null && beatMap.beats.Length > 0)
            {
                if(beatMap.dbWindows==null || beatMap.dbWindows.Length==0 || beatMap.dbWindowSeconds<=0)
                {
                    Debug.LogError("BGM decibel data is missing. Run Night Run > Analyze BGM and rebuild choreography.");
                    return;
                }
                cues.AddRange(BeatChoreography.Generate(beatMap,Duration,choreographySeed,musicTimingOffset));
                return;
            }
            if (phases == null) return;
            var ordered = (ShowPhase[])phases.Clone();
            Array.Sort(ordered, (a,b) => a.startTime.CompareTo(b.startTime));
            for (int p = 0; p < ordered.Length; p++)
            {
                var phase = ordered[p];
                float end = p + 1 < ordered.Length ? ordered[p + 1].startTime : Duration - 5;
                int beat = 0;
                for (float t = Mathf.Max(launchLifetime + .1f, phase.startTime); t < Mathf.Min(end, Duration - 5); t += Mathf.Max(.25f, phase.interval))
                {
                    int count = Mathf.Clamp(phase.lanes, 1, 5);
                    for (int lane = 0; lane < count; lane++)
                    {
                        float x = count == 1 ? (phase.sweep ? (beat % 5 - 2) * 9 : Mathf.Sin(beat * 2.1f) * 17) : Mathf.Lerp(-24, 24, lane / (float)(count - 1));
                        cues.Add(new FireworkCue { explosionTime = t + (phase.sweep ? lane * .16f : 0), position = new Vector3(x, 0, 8 + (beat % 3) * 5), style = phase.style, color = beat % 3 == 2 ? Color.Lerp(phase.color, Color.white, .35f) : phase.color, size =  .85f + (beat % 3) * .12f });
                    }
                    beat++;
                }
            }
            if (accents != null) cues.AddRange(accents);
            // Finish early enough that the longest willow trail fades before the music ends.
            if (Duration > 12)
                for (int i = -1; i <= 1; i++) cues.Add(new FireworkCue { explosionTime = Duration - 7, position = new Vector3(i * 21, 0, 15), style = 2, color = new Color(1, .68f, .25f), size = 1.25f });
            cues.RemoveAll(c => c.explosionTime < launchLifetime || c.explosionTime > Duration - 4);
            cues.Sort((a,b) => a.explosionTime.CompareTo(b.explosionTime));
        }

        public void Begin(float at = 0)
        {
            StopShow();
            if (fade != null) fade.postExposure.value = 0;
            BuildCues();
            startOffset = Mathf.Clamp(at, 0, Mathf.Max(0, Duration - .01f));
            Playhead = startOffset;
            nextCue = 0;
            while (nextCue < cues.Count && LaunchTime(cues[nextCue]) < startOffset) nextCue++;
            origin = AudioSettings.dspTime + .15;
            if (music != null && bgm != null)
            {
                music.clip = bgm;
                music.loop = false;
                music.pitch = 1;
                music.timeSamples = Mathf.Min(bgm.samples-1, Mathf.RoundToInt(startOffset * bgm.frequency));
                music.PlayScheduled(origin);
            }
            IsPlaying = true;
            IsPaused = false;
            FiredCount = 0;
            MaxLaunchCorrection = 0;
            ObservedExplosions=0;MaxExplosionError=0;totalExplosionError=0;
            MaxPresentationDelay=0;
        }

        public void TogglePause()
        {
            if (!IsPlaying) return;
            IsPaused = !IsPaused;
            if (IsPaused)
            {
                if (music) music.Pause();
                pausedSystems.Clear();
                foreach (var root in active)
                    foreach (var ps in root.GetComponentsInChildren<ParticleSystem>())
                        if (ps.isPlaying) { pausedSystems.Add(ps); ps.Pause(false); }
                foreach (var source in soundSources) source.Pause();
            }
            else
            {
                startOffset = Playhead;
                origin = AudioSettings.dspTime;
                if (music && bgm) music.UnPause();
                foreach (var ps in pausedSystems) if (ps) ps.Play(false);
                pausedSystems.Clear();
                foreach (var source in soundSources) source.UnPause();
            }
        }

        public void StopShow()
        {
            if (music) music.Stop();
            foreach (var source in soundSources) if (source) source.Stop();
            foreach (var ps in active) ReturnToPool(ps);
            active.Clear();
            pendingSounds.Clear(); soundPositions.Clear(); soundColors.Clear();
            if (waterReflection) waterReflection.Clear();
            pausedSystems.Clear();
            explosionTargets.Clear();
            simulationTimes.Clear();
            retirementTimes.Clear();
            seamFadeOrigins.Clear();
            IsPlaying = false; IsPaused = false;
            flash = 0;
        }

        void Update()
        {
            if (!IsPlaying || IsPaused) return;
            Playhead = Mathf.Clamp(startOffset + (float)(AudioSettings.dspTime - origin), startOffset, Duration);
            if (AudioSettings.dspTime < origin) return;
            // Measure within the player frame: an editor eval can stall rendering while
            // the audio thread continues, so querying these separately is misleading.
            if(music && bgm && music.isPlaying)
                AudioClockDelta=music.timeSamples/(float)bgm.frequency-Playhead;
            while (nextCue < cues.Count && LaunchTime(cues[nextCue]) <= Playhead)
            {
                var cue = cues[nextCue++];
                // Don't dump a backlog of expired effects after a stalled frame.
                if (Playhead <= cue.explosionTime) Launch(cue);
            }
            for (int i = pendingSounds.Count - 1; i >= 0; i--)
                if (Playhead >= pendingSounds[i])
                {
                    if(Playhead-pendingSounds[i]<.1f) PlayExplosion(soundPositions[i], i);
                    if(waterReflection) waterReflection.Flash(soundPositions[i], soundColors[i]);
                    pendingSounds.RemoveAt(i); soundPositions.RemoveAt(i);
                    soundColors.RemoveAt(i);
                    flash = .6f;
                }
            for (int i = active.Count - 1; i >= 0; i--)
            {
                var root=active[i];
                float dt=Mathf.Max(0,Playhead-simulationTimes[root]);
                // ParticleSystem.Simulate leaves the system paused: no second,
                // frame-time clock can run it ahead or behind the audio timeline.
                if(dt>0) AdvanceParticles(root,dt);
                simulationTimes[root]=Playhead;
                if(seamFadeOrigins.TryGetValue(root,out float fadeOrigin))
                    SetSeamFade(root,BeatChoreography.SeamFade(fadeOrigin,Playhead));
                if(explosionTargets.TryGetValue(root,out float expected))
                {
                    var explosion=root.subEmitters.GetSubEmitterSystem(0);
                    if(explosion.particleCount>0)
                    {
                        int count=explosion.GetParticles(observedParticles);
                        float age=count>0?observedParticles[0].startLifetime-observedParticles[0].remainingLifetime:0;
                        float error=Mathf.Abs(Playhead-age-expected);
                        MaxPresentationDelay=Mathf.Max(MaxPresentationDelay,Mathf.Max(0,Playhead-expected));
                        ObservedExplosions++;totalExplosionError+=error;MaxExplosionError=Mathf.Max(MaxExplosionError,error);
                        explosionTargets.Remove(root);
                    }
                }
                // A manually paused sub-emitter may report IsAlive because it *could*
                // emit again. Also use the known one-shot lifetime to retire the pool entry.
                if (Playhead>=retirementTimes[root] || !root.IsAlive(true))
                { explosionTargets.Remove(root);simulationTimes.Remove(root);retirementTimes.Remove(root);ReturnToPool(root); active.RemoveAt(i); }
            }
            flash = Mathf.MoveTowards(flash, 0, Time.unscaledDeltaTime * 2);
            if (stageLight) stageLight.intensity = .08f + flash;
            if (showCamera)
            {
                float finale = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(Duration * .72f, Duration * .9f, Playhead));
                showCamera.fieldOfView = Mathf.Lerp(52, 59, finale);
            }
            if (fade != null) fade.postExposure.value = Mathf.Lerp(0, -12, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(Duration - 2, Duration, Playhead)));
            if (Playhead >= Duration) StopShow();
        }

        void Launch(FireworkCue cue)
        {
            if (fireworks == null || fireworks.Length == 0 || active.Count >= 36) return;
            int style = Mathf.Clamp(cue.style, 0, Mathf.Min(3, fireworks.Length - 1));
            if (!fireworks[style]) return;
            ParticleSystem ps;
            if (pools[style].Count > 0) ps = pools[style].Dequeue();
            else { ps = Instantiate(fireworks[style], transform); styles[ps] = style; }
            ps.gameObject.SetActive(true);
            SetSeamFade(ps,1);
            if(cue.explosionTime>=11 && cue.explosionTime<17)seamFadeOrigins[ps]=cue.explosionTime;
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            // The entire effect stays beyond the skyline at z=85, including burst spread.
            Vector3 launchPosition = new Vector3(cue.position.x, 2, 120);
            ps.transform.position = launchPosition;
            float rise=cue.flightTime>0?cue.flightTime:launchLifetime;
            Vector3 target=launchPosition+new Vector3(cue.drift,cue.height * 1.35f,0);
            Vector3 acceleration=Physics.gravity*ps.main.gravityModifier.constant;
            Vector3 velocity=(target-launchPosition-.5f*acceleration*rise*rise)/rise;
            ps.transform.rotation = Quaternion.LookRotation(velocity.normalized,Vector3.back);
            int index=0;
            foreach (var child in ps.GetComponentsInChildren<ParticleSystem>(true))
            {
                var m = child.main;
                m.startColor = cue.color;
                m.useUnscaledTime = true;
                child.useAutoRandomSeed=false;child.randomSeed=cue.seed+(uint)(++index*7919);
                if (child == ps) { m.startLifetime = rise; m.startSpeed = velocity.magnitude; }
                else
                {
                    bool glow=child.name=="Afterglow";
                    m.startSize = glow ? .2f : .38f * Mathf.Sqrt(cue.size);
                    // Scale the burst radius, not just the thickness of its particles.
                    m.startSpeed = (glow?.5f:style==2?7:11)*cue.size;
                    var limit=child.limitVelocityOverLifetime;
                    if(limit.enabled)limit.limit=7*cue.size;
                    if(!glow)child.transform.localRotation=Quaternion.Euler(90,0,(cue.seed%70)-35f);
                }
            }
            ps.Play(false); // Child explosions are exclusively started by Death sub emitters.
            float late=Mathf.Max(0,Playhead-LaunchTime(cue));
            AdvanceParticles(ps,late);
            MaxLaunchCorrection=Mathf.Max(MaxLaunchCorrection,late);
            active.Add(ps);
            explosionTargets[ps]=cue.explosionTime;
            simulationTimes[ps]=Playhead;
            float tail=0;
            foreach(var child in ps.GetComponentsInChildren<ParticleSystem>(true))
                if(child!=ps)tail+=child.main.startLifetime.constantMax;
            retirementTimes[ps]=cue.explosionTime+tail+.15f;
            FiredCount++;
            pendingSounds.Add(cue.explosionTime);
            soundPositions.Add(target);
            soundColors.Add(cue.color);
        }

        float LaunchTime(FireworkCue cue)=>cue.explosionTime-(cue.flightTime>0?cue.flightTime:launchLifetime);

        static readonly ParticleSystem.Particle[] depthParticles = new ParticleSystem.Particle[1000];
        static void AdvanceParticles(ParticleSystem ps,float delta)
        {
            // Small exact steps also process Death sub-emitter events at the right
            // point inside a long frame; eight seconds exceeds every effect's life.
            float left=Mathf.Min(delta,8);
            if(left<=0) {ps.Pause(true);return;}
            var children=ps.GetComponentsInChildren<ParticleSystem>();
            while(left>.000001f)
            {
                float step=Mathf.Min(left,1f/120f);
                ps.Simulate(step,true,false,false);
                // Explosions are authored as 3D spheres. Prevent individual sparks
                // crossing the skyline plane while retaining their vertical fall.
                foreach(var child in children)
                {
                    if(child==ps || child.particleCount==0) continue;
                    int count=child.GetParticles(depthParticles);
                    for(int i=0;i<count;i++)
                    {
                        var p=depthParticles[i];var pos=p.position;var vel=p.velocity;
                        pos.z=120;vel.z=0;p.position=pos;p.velocity=vel;depthParticles[i]=p;
                    }
                    child.SetParticles(depthParticles,count);
                }
                left-=step;
            }
        }

        void ReturnToPool(ParticleSystem ps)
        {
            if (!ps) return;
            seamFadeOrigins.Remove(ps);
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.gameObject.SetActive(false);
            pools[styles[ps]].Enqueue(ps);
        }

        void SetSeamFade(ParticleSystem root,float alpha)
        {
            if(seamFadeBlock==null)seamFadeBlock=new MaterialPropertyBlock();
            foreach(var renderer in root.GetComponentsInChildren<ParticleSystemRenderer>(true))
            {
                renderer.GetPropertyBlock(seamFadeBlock);
                seamFadeBlock.SetFloat(ShowFadeId,alpha);
                renderer.SetPropertyBlock(seamFadeBlock);
            }
        }

        void PlayExplosion(Vector3 position, int seed)
        {
            if (explosions == null || explosions.Length == 0) return;
            foreach (var source in soundSources)
                if (!source.isPlaying)
                {
                    source.transform.position = position;
                    source.clip = explosions[Mathf.Abs(seed) % explosions.Length];
                    source.volume = sfxVolume;
                    source.pitch = .9f + (seed % 4) * .06f;
                    source.Play();
                    break;
                }
        }

        void OnDisable() { StopShow(); }
    }
}
