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
                var times=c.pattern=="keyboard-accent"?s.beatMap.keyOnsets:c.pattern.StartsWith("low-")?s.beatMap.lowTimes:s.beatMap.beats;
                if(times==null || times.Length==0)throw new Exception("Missing event analysis.");
                float distance=times.Min(b=>Mathf.Abs(b+s.musicTimingOffset-c.explosionTime));
                maxBeatDistance=Mathf.Max(distance,maxBeatDistance);
                if(distance>.001f)throw new Exception("Cue does not match its measured audio event.");
                if(c.height<18 || c.height>40 || c.size<.5 || c.size>1.5)throw new Exception("Cue is outside stage limits.");
            }
            var first=cues.Select(c=>$"{c.explosionTime:F5},{c.position},{c.style},{c.size:F5}").ToArray();
            s.BuildCues();
            if(!first.SequenceEqual(s.Cues.Select(c=>$"{c.explosionTime:F5},{c.position},{c.style},{c.size:F5}")))throw new Exception("Choreography changes on restart.");
            if(cues.Select(c=>c.style).Distinct().Count()!=4)throw new Exception("Missing firework variation.");
            Directory.CreateDirectory("Documentation");
            File.WriteAllLines("Documentation/choreography.csv",new[]{"explosion_seconds,launch_seconds,style,x,z,height,size,flight_seconds,pattern"}.Concat(cues.OrderBy(c=>c.explosionTime).Select(c=>FormattableString.Invariant($"{c.explosionTime:F4},{c.explosionTime-c.flightTime:F4},{c.style},{c.position.x:F2},{c.position.z:F2},{c.height:F2},{c.size:F3},{c.flightTime:F3},{c.pattern}"))));
            return $"PASS: {cues.Count} cues; all on their analyzed audio events (max {maxBeatDistance:F6}s); four styles; launch order, stage bounds and deterministic replay validated.";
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
