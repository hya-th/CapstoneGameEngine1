using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace NightRun.Editor
{
    public static class MusicAnalyzer
    {
        const int Rate = 11025, Window = 512, Hop = 110;
        const float Step = Hop / (float)Rate;

        [MenuItem("Night Run/Analyze BGM and rebuild choreography")]
        public static void AnalyzeShow()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop playback before analyzing.");
            var show = UnityEngine.Object.FindFirstObjectByType<NightRunShow>();
            if (!show || !show.bgm) throw new InvalidOperationException("Assign a BGM AudioClip first.");
            var clip = show.bgm;
            if (clip.loadType != AudioClipLoadType.DecompressOnLoad)
                throw new InvalidOperationException("Set the BGM Load Type to Decompress On Load before analysis.");
            clip.LoadAudioData();
            float[] interleaved = new float[clip.samples * clip.channels];
            if (!clip.GetData(interleaved, 0)) throw new InvalidOperationException("AudioClip PCM samples are not available.");
            // Average 0.5 s RMS dBFS windows across both channels. Silence is
            // floored at -80 dBFS; the shorter last window is duration-weighted.
            int dbWindowSamples=Math.Max(1,clip.frequency/2);
            float dbWindowSeconds=dbWindowSamples/(float)clip.frequency;
            var dbWindows=new List<float>();double weightedDb=0;
            for(int start=0;start<clip.samples;start+=dbWindowSamples)
            {
                int count=Math.Min(dbWindowSamples,clip.samples-start);double squares=0;
                for(int sample=0;sample<count;sample++)
                    for(int channel=0;channel<clip.channels;channel++)
                    {float v=interleaved[(start+sample)*clip.channels+channel];squares+=v*v;}
                double rmsLevel=Math.Sqrt(squares/(count*(double)clip.channels));
                float db=(float)Math.Max(-80,20*Math.Log10(Math.Max(.0001,rmsLevel)));
                dbWindows.Add(db);weightedDb+=db*count;
            }
            float averageDb=(float)(weightedDb/clip.samples);
            int samples = (int)(clip.length * Rate);
            var mono = new float[samples];
            for (int i=0; i<samples; i++)
            {
                double pos = i * (double)clip.frequency / Rate;
                int a = Math.Min((int)pos, clip.samples-2);
                float frac = (float)(pos-a);
                // Use the first channel to avoid cancellation of stereo material.
                mono[i] = Mathf.Lerp(interleaved[a*clip.channels], interleaved[(a+1)*clip.channels], frac);
            }
            int frames=(samples-Window)/Hop;
            var flux=new float[frames]; var lowFlux=new float[frames]; var keyFlux=new float[frames]; var rms=new float[frames];
            var re=new double[Window]; var im=new double[Window]; var previous=new double[Window/2];
            for(int f=0;f<frames;f++)
            {
                double sum=0;
                for(int j=0;j<Window;j++)
                {
                    float sample=mono[f*Hop+j]; sum+=sample*sample;
                    re[j]=sample*(.5-.5*Math.Cos(2*Math.PI*j/(Window-1))); im[j]=0;
                }
                rms[f]=(float)Math.Sqrt(sum/Window);
                FFT(re,im);
                double novelty=0, lowNovelty=0, keyNovelty=0;
                for(int k=2;k<Window/2;k++)
                {
                    double mag=Math.Log(1+Math.Sqrt(re[k]*re[k]+im[k]*im[k])*10);
                    // Emphasize low percussion while retaining piano / snare attacks.
                    double weight=k<10?2.5:k<90?1:.5;
                    double rise=Math.Max(0,mag-previous[k]);
                    novelty+=rise*weight;
                    // Approximately 43–258 Hz: a proxy for the prominent low
                    // rhythmic attacks, not isolation of any specific instrument.
                    if(k>=2 && k<=12) lowNovelty+=rise;
                    // 300 Hz–3 kHz contains keyboard attacks, but also vocals,
                    // guitars and percussion; this is not instrument isolation.
                    if(k>=14 && k<=139) keyNovelty+=rise;
                    previous[k]=mag;
                }
                flux[f]=(float)novelty;
                lowFlux[f]=(float)lowNovelty;
                keyFlux[f]=(float)keyNovelty;
            }
            // Remove the local floor to avoid bias towards simply louder passages.
            var noveltyCurve=new float[frames];
            for(int f=0;f<frames;f++)
            {
                double mean=0;int n=0;
                for(int j=Math.Max(0,f-20);j<=Math.Min(frames-1,f+20);j++){mean+=flux[j];n++;}
                noveltyCurve[f]=Mathf.Max(0,flux[f]-(float)(mean/n)*.8f);
            }
            float scale=Quantile(noveltyCurve,.95f);
            for(int f=0;f<frames;f++)noveltyCurve[f]=Mathf.Min(3,noveltyCurve[f]/Mathf.Max(.001f,scale));
            var lowCurve=new float[frames];
            for(int f=0;f<frames;f++)
            {
                double mean=0;int n=0;
                for(int j=Math.Max(0,f-20);j<=Math.Min(frames-1,f+20);j++){mean+=lowFlux[j];n++;}
                lowCurve[f]=Mathf.Max(0,lowFlux[f]-(float)(mean/n)*.8f);
            }
            float lowScale=Quantile(lowCurve,.95f);
            for(int f=0;f<frames;f++)lowCurve[f]=lowCurve[f]/Mathf.Max(.001f,lowScale);
            var candidates=new List<(float bpm,double score)>();
            for(float bpm=90;bpm<=180;bpm+=.1f)
            {
                double lag=60/bpm/Step, score=0;
                for(int f=100;f<frames-(int)lag*2-1;f++)
                    score+=noveltyCurve[f]*(At(noveltyCurve,f+lag)+.5*At(noveltyCurve,f+2*lag));
                candidates.Add((bpm,score));
            }
            var tempos=new List<float>();
            foreach(var c in candidates.OrderByDescending(c=>c.score))
                if(tempos.All(t=>Math.Abs(t-c.bpm)>2)) {tempos.Add(c.bpm);if(tempos.Count==6)break;}
            float bestBpm=0,bestOffset=0;double bestScore=-1;
            // Search both tempo and phase against the entire recording, not a guessed intro.
            foreach(float center in tempos)
            for(float bpm=center-.7f;bpm<=center+.7f;bpm+=.02f)
            {
                float period=60/bpm;
                for(float offset=0;offset<period;offset+=Step)
                {
                    double score=0;int count=0;
                    for(double t=offset+3;t<clip.length-3;t+=period)
                    {
                        // Start on the same phase after ignoring the first 3 s.
                        double grid=t-3;
                        if(grid<3)continue;
                        double frame=(grid-Window/(2.0*Rate))/Step;
                        score+=Math.Max(At(noveltyCurve,frame),Math.Max(At(noveltyCurve,frame-1),At(noveltyCurve,frame+1)));
                        count++;
                    }
                    score/=Math.Max(1,count);
                    if(score>bestScore){bestScore=score;bestBpm=bpm;bestOffset=offset;}
                }
            }
            var beats=new List<float>();var strengths=new List<float>();var energies=new List<float>();var lowStrengths=new List<float>();var lowTimes=new List<float>();
            var onsetTimes=new List<float>();
            float centerTime=Window/(2f*Rate);
            for(int f=2;f<frames-2;f++)
                if(noveltyCurve[f]>.25f && noveltyCurve[f]>=noveltyCurve[f-1] && noveltyCurve[f]>noveltyCurve[f+1])
                    onsetTimes.Add(f*Step+centerTime);
            float low=Quantile(rms,.15f), high=Quantile(rms,.85f);
            var keyCurve=new float[frames];
            for(int f=0;f<frames;f++)
            {
                double mean=0;int n=0;
                for(int j=Math.Max(0,f-20);j<=Math.Min(frames-1,f+20);j++){mean+=keyFlux[j];n++;}
                keyCurve[f]=Mathf.Max(0,keyFlux[f]-(float)(mean/n)*.8f);
            }
            float keyScale=Quantile(keyCurve,.97f);
            var keyTimes=new List<float>();var keyValues=new List<float>();var keyEnergies=new List<float>();
            for(int f=3;f<frames-3;f++)
            {
                if(keyCurve[f]<keyScale*.48f || keyCurve[f]<keyCurve[f-1] || keyCurve[f]<=keyCurve[f+1])continue;
                int onset=AttackStart(keyCurve,f);
                float time=onset*Step+centerTime;
                if(keyTimes.Count>0 && time-keyTimes[keyTimes.Count-1]<.16f)
                {
                    if(keyValues[keyValues.Count-1]>=keyCurve[f])continue;
                    keyTimes.RemoveAt(keyTimes.Count-1);keyValues.RemoveAt(keyValues.Count-1);keyEnergies.RemoveAt(keyEnergies.Count-1);
                }
                double sum=0;int count=0;
                for(int j=Math.Max(0,f-80);j<=Math.Min(frames-1,f+80);j++){sum+=rms[j];count++;}
                keyTimes.Add(time);keyValues.Add(keyCurve[f]);
                keyEnergies.Add(Mathf.Clamp01(((float)(sum/count)-low)/Mathf.Max(.0001f,high-low)));
            }
            for(int i=0;i<keyValues.Count;i++)keyValues[i]=Mathf.Clamp01(keyValues[i]/Mathf.Max(.001f,keyScale));
            double beatPeriod=60.0/bestBpm;
            for(double t=bestOffset;t<clip.length;t+=beatPeriod)
            {
                int f=Mathf.Clamp(Mathf.RoundToInt(((float)t-centerTime)/Step),2,frames-3), peak=f;
                for(int j=Math.Max(2,f-3);j<=Math.Min(frames-3,f+3);j++) if(noveltyCurve[j]>noveltyCurve[peak])peak=j;
                float time=noveltyCurve[peak]>.25f?peak*Step+centerTime:(float)t;
                beats.Add(Mathf.Max(0,time));strengths.Add(Mathf.Clamp01(noveltyCurve[peak]/1.5f));
                float lowPeak=0;int lowPeakFrame=f;
                for(int j=Math.Max(0,f-5);j<=Math.Min(frames-1,f+5);j++)
                    if(lowCurve[j]>lowPeak){lowPeak=lowCurve[j];lowPeakFrame=j;}
                lowStrengths.Add(lowPeak);
                lowTimes.Add(lowPeak>0?AttackStart(lowCurve,lowPeakFrame)*Step+centerTime:time);
                double e=0;int n=0;
                for(int j=Math.Max(0,f-80);j<=Math.Min(frames-1,f+80);j++){e+=rms[j];n++;}
                energies.Add(Mathf.Clamp01(((float)(e/n)-low)/Mathf.Max(.0001f,high-low)));
            }
            int phraseOffset=0;float phaseScore=-1;
            // Peak picking changes the distribution, so normalize after selecting
            // beat-local peaks instead of saturating almost every peak at one.
            float lowFloor=Quantile(lowStrengths.ToArray(),.1f), lowCeil=Quantile(lowStrengths.ToArray(),.95f);
            for(int i=0;i<lowStrengths.Count;i++)
                lowStrengths[i]=Mathf.Clamp01((lowStrengths[i]-lowFloor)/Mathf.Max(.001f,lowCeil-lowFloor));
            for(int phase=0;phase<4;phase++)
            {
                float score=0;for(int i=phase;i<strengths.Count;i+=4)score+=strengths[i];
                if(score>phaseScore){phaseScore=score;phraseOffset=phase;}
            }
            const string path="Assets/NightRun/Settings/MusicBeatMap.asset";
            var map=AssetDatabase.LoadAssetAtPath<MusicBeatMap>(path);
            if(!map){map=ScriptableObject.CreateInstance<MusicBeatMap>();AssetDatabase.CreateAsset(map,path);}
            map.clip=clip;map.sourceHash=AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(clip)).ToString();
            map.bpm=bestBpm;map.gridOffset=bestOffset;map.phraseOffset=phraseOffset;map.confidence=(float)bestScore;
            map.beats=beats.ToArray();map.strength=strengths.ToArray();map.energy=energies.ToArray();map.onsets=onsetTimes.ToArray();
            map.lowStrength=lowStrengths.ToArray();
            map.lowTimes=lowTimes.ToArray();
            map.keyOnsets=keyTimes.ToArray();map.keyStrength=keyValues.ToArray();map.keyEnergy=keyEnergies.ToArray();
            map.dbWindowSeconds=dbWindowSeconds;map.averageDb=averageDb;map.dbWindows=dbWindows.ToArray();
            show.beatMap=map;show.previewStart=0;
            EditorUtility.SetDirty(map);EditorUtility.SetDirty(show);
            EditorSceneManager.MarkSceneDirty(show.gameObject.scene);
            EditorSceneManager.SaveScene(show.gameObject.scene);AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Documentation");
            File.WriteAllText("Documentation/music-analysis.json",JsonUtility.ToJson(new AnalysisReport{clip=clip.name,duration=clip.length,bpm=bestBpm,offset=bestOffset,score=(float)bestScore,beats=map.beats,energy=map.energy,strength=map.strength,onsets=map.onsets,lowTimes=map.lowTimes,lowStrength=map.lowStrength,keyOnsets=map.keyOnsets,keyStrength=map.keyStrength,keyEnergy=map.keyEnergy,dbWindowSeconds=map.dbWindowSeconds,averageDb=map.averageDb,dbWindows=map.dbWindows},true));
            Debug.Log($"Analyzed {clip.name}: {clip.length:F3}s, {bestBpm:F3} BPM, phase {bestOffset:F3}s, {beats.Count} beats; fit {bestScore:F3}.");
        }

        [Serializable] class AnalysisReport {public string clip;public float duration,bpm,offset,score,dbWindowSeconds,averageDb;public float[] beats,energy,strength,onsets,lowTimes,lowStrength,keyOnsets,keyStrength,keyEnergy,dbWindows;}
        // Walk back from the flux peak to its leading edge (up to 50 ms).
        static int AttackStart(float[] curve,int peak)
        {
            int start=peak;float threshold=curve[peak]*.3f;
            while(start>0 && peak-start<5 && curve[start-1]>=threshold)start--;
            return start;
        }
        static float Quantile(float[] values,float q){var sorted=(float[])values.Clone();Array.Sort(sorted);return sorted[(int)((sorted.Length-1)*q)];}
        static double At(float[] values,double x){int i=(int)x;if(i<0||i>=values.Length-1)return 0;return values[i]+(values[i+1]-values[i])*(x-i);}
        static void FFT(double[] re,double[] im)
        {
            int n=re.Length;
            for(int i=1,j=0;i<n;i++){int bit=n>>1;for(; (j&bit)!=0;bit>>=1)j^=bit;j^=bit;if(i<j){(re[i],re[j])=(re[j],re[i]);(im[i],im[j])=(im[j],im[i]);}}
            for(int len=2;len<=n;len<<=1)
            {
                double angle=-2*Math.PI/len,wr0=Math.Cos(angle),wi0=Math.Sin(angle);
                for(int i=0;i<n;i+=len)
                {
                    double wr=1,wi=0;
                    for(int j=0;j<len/2;j++)
                    {
                        int a=i+j,b=a+len/2;double vr=re[b]*wr-im[b]*wi,vi=re[b]*wi+im[b]*wr;
                        re[b]=re[a]-vr;im[b]=im[a]-vi;re[a]+=vr;im[a]+=vi;
                        double w=wr*wr0-wi*wi0;wi=wr*wi0+wi*wr0;wr=w;
                    }
                }
            }
        }
    }
}
