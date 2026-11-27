using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;

namespace NightRun.Editor
{
    public static class ChoreographyValidation
    {
        static readonly float[] Positions={0,76,140,220,251};
        static int segment;
        static double next;
        static int startFrame;
        static readonly List<Segment> results=new List<Segment>();
        [Serializable] class Segment {public float start,end,meanExplosionError,maxExplosionError,maxPresentationDelay,audioClockDelta;public int frames,fired,observed,active;}
        [Serializable] class Report {public string result;public int cueCount,styles,simultaneousMixedGroups;public float maxBeatDistance;public Segment[] segments;}

        public static string ValidateCues()
        {
            var s=UnityEngine.Object.FindFirstObjectByType<NightRunShow>();
            if(!s || !s.beatMap || s.beatMap.clip!=s.bgm)throw new Exception("BGM and beat map do not match.");
            s.BuildCues();
            var cues=s.Cues;
            float previous=-1,maxBeatDistance=0;
            foreach(var c in cues)
            {
                float launch=c.explosionTime-c.flightTime;
                if(launch<previous || launch<0)throw new Exception("Launch order is invalid.");
                previous=launch;
                var pattern=c.pattern.StartsWith("quiet-")?c.pattern.Substring(6):c.pattern.StartsWith("loud-")?c.pattern.Substring(5):c.pattern;
                var times=pattern=="keyboard-accent"?s.beatMap.keyOnsets:pattern.StartsWith("low-")?s.beatMap.lowTimes:s.beatMap.beats;
                if(times==null || times.Length==0)throw new Exception("Missing event analysis.");
                float distance=times.Min(b=>Mathf.Abs(b+s.musicTimingOffset-c.explosionTime));
                maxBeatDistance=Mathf.Max(distance,maxBeatDistance);
                if(distance>.001f)throw new Exception("Cue does not match its measured audio event.");
                if(c.height<18 || c.height>40 || c.size<.5 || c.size>1.5)throw new Exception("Cue is outside stage limits.");
            }
            var chronological=cues.OrderBy(c=>c.explosionTime).ToArray();
            int quietCount=0,loudCount=0;float prior=-100;bool previousQuiet=false;
            foreach(var c in chronological)
            {
                if(c.explosionTime>=17f)break;
                bool quiet=s.beatMap.DbAt(c.explosionTime)<s.beatMap.averageDb;
                if(quiet)
                {
                    quietCount++;
                    if(c.color!=new Color(.2f,.85f,1f) || c.size!=.58f || c.style!=0 || c.explosionTime-prior<2.199f)
                        throw new Exception("Below-average cue violates the single-color, small, slow rule.");
                }
                else {loudCount++;float gap=c.explosionTime-prior;bool sameLoudBurst=!previousQuiet && Mathf.Abs(gap)<.0001f;
                    if(c.size<.95f || (!sameLoudBurst && gap<(previousQuiet?2.199f:.379f)))throw new Exception("Above-average cue violates the size or transition-gap rule.");}
                prior=c.explosionTime;previousQuiet=quiet;
            }
            if(quietCount==0 || loudCount==0)throw new Exception("Both decibel regimes should be represented in the opening.");
            var opening=BeatChoreography.GenerateDecibel(s.beatMap,s.Duration,s.choreographySeed,s.musicTimingOffset).Where(c=>c.explosionTime<17).ToArray();
            var later=LegacyBeatChoreography.Generate(s.beatMap,s.Duration,s.choreographySeed,s.musicTimingOffset).Where(c=>c.explosionTime>=17.9f).ToArray();
            foreach(var c in later)
                if(c.explosionTime<18.1f && c.explosionTime-c.flightTime<17.05f)c.flightTime=c.explosionTime-17.05f;
            string Signature(FireworkCue c)=>$"{c.explosionTime:R}|{c.flightTime:R}|{c.position}|{c.height:R}|{c.size:R}|{c.style}|{c.color}|{c.drift:R}|{c.seed}|{c.pattern}";
            if(!cues.Where(c=>c.explosionTime<17).Select(Signature).SequenceEqual(opening.Select(Signature)) ||
               !cues.Where(c=>c.explosionTime>=17).Select(Signature).SequenceEqual(later.Select(Signature)))
                throw new Exception("The combined cues do not match the source arrangements.");
            var boundary=cues.OrderBy(c=>c.explosionTime).Where(c=>c.explosionTime>14 && c.explosionTime<19).ToArray();
            if(boundary.Length<4 || boundary[2].explosionTime-boundary[1].explosionTime>=boundary[1].explosionTime-boundary[0].explosionTime ||
               boundary[3].explosionTime-boundary[2].explosionTime>=boundary[2].explosionTime-boundary[1].explosionTime)
                throw new Exception("The seam intervals do not gradually accelerate.");
            if(boundary.Any(c=>c.explosionTime>=17 && c.explosionTime-c.flightTime<17))
                throw new Exception("A post-seam rocket launches before the boundary.");
            if(BeatChoreography.SeamFade(14.26f,16.45f)>.001f || BeatChoreography.SeamFade(16.56f,17f)>.001f)
                throw new Exception("A previous tail can remain at the transition.");
            var first=cues.Select(c=>$"{c.explosionTime:F5},{c.position},{c.style},{c.size:F5}").ToArray();
            s.BuildCues();
            if(!first.SequenceEqual(s.Cues.Select(c=>$"{c.explosionTime:F5},{c.position},{c.style},{c.size:F5}")))throw new Exception("Choreography changes on restart.");
            if(cues.Select(c=>c.style).Distinct().Count()!=4)throw new Exception("Missing firework variation.");
            Directory.CreateDirectory("Documentation");
            File.WriteAllLines("Documentation/choreography.csv",new[]{"explosion_seconds,launch_seconds,dbfs,regime,style,x,z,height,size,flight_seconds,pattern"}.Concat(cues.OrderBy(c=>c.explosionTime).Select(c=>FormattableString.Invariant($"{c.explosionTime:F4},{c.explosionTime-c.flightTime:F4},{s.beatMap.DbAt(c.explosionTime):F2},{(s.beatMap.DbAt(c.explosionTime)<s.beatMap.averageDb?"quiet":"loud")},{c.style},{c.position.x:F2},{c.position.z:F2},{c.height:F2},{c.size:F3},{c.flightTime:F3},{c.pattern}"))));
            return $"PASS: {cues.Count} cues; opening {quietCount} below and {loudCount} at/above {s.beatMap.averageDb:F2} dBFS; event alignment, seam fade and accelerating gaps validated.";
        }

        public static string StartPlaybackCheck()
        {
            if(!EditorApplication.isPlaying)throw new Exception("Enter Play mode first.");
            ValidateCues();results.Clear();segment=0;
            EditorApplication.update-=Tick;
            StartSegment();EditorApplication.update+=Tick;
            return "Playback check started: opening, sustained dense section, quiet, finale and ending (about 70 seconds).";
        }
        static void StartSegment()
        {
            var s=UnityEngine.Object.FindFirstObjectByType<NightRunShow>();
            s.Begin(Positions[segment]);startFrame=Time.frameCount;
            next=segment==Positions.Length-1?s.Duration:Positions[segment]+(segment==1?36:8);
        }
        static void Tick()
        {
            if(!EditorApplication.isPlaying){EditorApplication.update-=Tick;return;}
            var s=UnityEngine.Object.FindFirstObjectByType<NightRunShow>();
            if(s.Playhead<next-.001)return;
            results.Add(new Segment{start=Positions[segment],end=s.Playhead,frames=Time.frameCount-startFrame,fired=s.FiredCount,observed=s.ObservedExplosions,
                meanExplosionError=s.MeanExplosionError,maxExplosionError=s.MaxExplosionError,maxPresentationDelay=s.MaxPresentationDelay,audioClockDelta=s.AudioClockDelta,active=s.ActiveCount});
            segment++;
            if(segment<Positions.Length){StartSegment();return;}
            EditorApplication.update-=Tick;
            bool pass=results.All(r=>r.frames>20 && r.observed>0 && r.maxExplosionError<.12f && Mathf.Abs(r.audioClockDelta)<.06f)
                && results[1].fired>20 && results[1].active<results[1].fired/2 && !s.IsPlaying && s.ActiveCount==0;
            var report=new Report{result=pass?"PASS":"REVIEW",cueCount=s.Cues.Count,styles=s.Cues.Select(c=>c.style).Distinct().Count(),
                simultaneousMixedGroups=s.Cues.GroupBy(c=>c.explosionTime).Count(g=>g.Select(c=>c.style).Distinct().Count()>1),maxBeatDistance=0,segments=results.ToArray()};
            File.WriteAllText("Documentation/beat-playback-validation.json",JsonUtility.ToJson(report,true));
            Debug.Log("Night Run playback verification: "+report.result);
        }
    }
}
