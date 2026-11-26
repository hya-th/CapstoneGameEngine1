using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace NightRun.Editor
{
    public static class FullShowReview
    {
        static float next;
        static int captures, frames;
        static float minimumDepth, nextDepthCheck;
        static int checkedParticles, violations;
        static readonly ParticleSystem.Particle[] particles=new ParticleSystem.Particle[1000];
        static string dir="Screenshots/full-show-review";
        public static string Begin()
        {
            if(!EditorApplication.isPlaying)throw new Exception("Play mode required");
            var show=UnityEngine.Object.FindFirstObjectByType<NightRunShow>();
            Directory.CreateDirectory(dir);next=0;captures=0;frames=0;
            minimumDepth=float.PositiveInfinity;nextDepthCheck=0;checkedParticles=0;violations=0;
            show.Begin(0);EditorApplication.update-=Tick;EditorApplication.update+=Tick;
            return "Full continuous show review started.";
        }
        static void Tick()
        {
            if(!EditorApplication.isPlaying){EditorApplication.update-=Tick;return;}
            var show=UnityEngine.Object.FindFirstObjectByType<NightRunShow>();
            frames++;
            if(show.Playhead>=nextDepthCheck)
            {
                foreach(var ps in show.GetComponentsInChildren<ParticleSystem>())
                {
                    if(ps.name!="Explosion" && ps.name!="Afterglow") continue;
                    int count=ps.GetParticles(particles);checkedParticles+=count;
                    for(int i=0;i<count;i++) {float z=particles[i].position.z;minimumDepth=Mathf.Min(minimumDepth,z);if(z<91)violations++;}
                }
                nextDepthCheck=show.Playhead+.1f;
            }
            if(show.Playhead>=next && next<show.Duration)
            {
                var cam=show.showCamera;
                var rt=RenderTexture.GetTemporary(640,360,24,RenderTextureFormat.ARGB32);
                var old=cam.targetTexture;var oldActive=RenderTexture.active;
                cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;
                var tex=new Texture2D(640,360,TextureFormat.RGB24,false);
                tex.ReadPixels(new Rect(0,0,640,360),0,0);tex.Apply();
                File.WriteAllBytes(Path.Combine(dir,$"frame_{next:000}.png"),tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);cam.targetTexture=old;RenderTexture.active=oldActive;RenderTexture.ReleaseTemporary(rt);
                captures++;next+=5;
            }
            if(!show.IsPlaying && show.Playhead>=show.Duration-.01f)
            {
                File.WriteAllText(Path.Combine(dir,"result.txt"),$"duration={show.Duration:F3}\nend={show.Playhead:F3}\nframes={frames}\ncaptures={captures}\nfired={show.FiredCount}\nobserved={show.ObservedExplosions}\ncheckedParticles={checkedParticles}\nminimumDepth={minimumDepth:F3}\ndepthViolations={violations}\n");
                EditorApplication.update-=Tick;
            }
        }
    }
}
