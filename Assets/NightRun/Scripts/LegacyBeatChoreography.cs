using System;
using System.Collections.Generic;
using UnityEngine;

namespace NightRun
{
    public static class LegacyBeatChoreography
    {
        public static List<FireworkCue> Generate(MusicBeatMap map, float duration, int seed, float offset)
        {
            var result=new List<FireworkCue>();
            var rng=new System.Random(seed);
            int previousPattern=-1, previousStyle=-1;
            Color[] palette={new Color(.2f,.85f,1),new Color(1,.25f,.55f),new Color(.62f,.35f,1),new Color(1,.64f,.2f),new Color(.4f,1,.68f)};
            for(int first=map.phraseOffset;first<map.beats.Length;first+=8)
            {
                float energy=map.energy[Math.Min(first,map.energy.Length-1)];
                int pattern=energy<.23f?7:rng.Next(7);
                if(pattern==previousPattern && pattern!=7)pattern=(pattern+1+rng.Next(5))%7;
                previousPattern=pattern;
                int direction=rng.Next(2)==0?-1:1;
                Color primary=palette[(first/32)%palette.Length], secondary=palette[(first/32+2)%palette.Length];
                for(int step=0;step<8 && first+step<map.beats.Length;step++)
                {
                    int beat=first+step;
                    float t=map.beats[beat]+offset;
                    bool hasLow=map.lowStrength!=null && map.lowStrength.Length==map.beats.Length;
                    bool hasLowTimes=hasLow && map.lowTimes!=null && map.lowTimes.Length==map.beats.Length;
                    float attack=hasLow?map.lowStrength[beat]:map.strength[beat];
                    float localEnergy=map.energy[beat];
                    if(t<1.9f || t>duration-9)continue;
                    bool fire=pattern switch
                    {
                        0 => step==0 || step==3 || step==6,
                        1 => step==0 || step==2 || step==5 || step==7,
                        2 => step<5,
                        3 => step==0 || step==4 || step==6,
                        4 => step==0 || step==3 || step==4 || step==7,
                        5 => step<3 || step==6,
                        6 => step%2==0,
                        _ => step==0 || (step==5 && map.strength[beat]>.65f)
                    };
                    if(hasLow)
                    {
                        // Strong low attacks get a shot even between motif accents;
                        // soft passages leave more space around weaker attacks.
                        fire=attack>(localEnergy<.32f?.68f:.48f) || (fire && attack>.25f);
                        if(localEnergy<.32f && step%2!=0 && attack<.85f)fire=false;
                    }
                    if(!fire)continue;
                    if(hasLowTimes)t=map.lowTimes[beat]+offset;
                    if(t<1.9f || t>duration-9)continue;
                    // Keep weak off-beats empty; silence is part of the choreography.
                    if(step%2==1 && map.strength[beat]<.18f)continue;
                    int count=(pattern==3 && step==4)||(pattern==6 && energy>.55f)?2:1;
                    if(energy>.65f && pattern==4 && step==0)count=3;
                    if(hasLow)
                        count=localEnergy>.62f && attack>.8f ? 3 : localEnergy>.48f && attack>.62f ? 2 : 1;
                    for(int j=0;j<count;j++)
                    {
                        int style=rng.Next(4);
                        if(style==previousStyle)style=(style+1+rng.Next(3))%4;
                        if(pattern==3 && step==0)style=2;
                        if(pattern==7)style=rng.Next(2)==0?1:2;
                        previousStyle=style;
                        float x=pattern==2?Mathf.Lerp(-23,23,step/4f)*direction:
                            pattern==5?(-21+step*15)*direction:
                            pattern==3 && step==0?Range(rng,-5,5):Range(rng,-23,23);
                        if(pattern==5 && step==6)x=-direction*14;
                        if(count>1)x=(j==0?-1:1)*Range(rng,10,23);
                        if(count==3 && j==2)x=Range(rng,-4,4);
                        x=Mathf.Clamp(x,-23,23);
                        float height=pattern==2?Mathf.Min(38,20+step*4):Range(rng,19,38);
                        if(count>1)height=(j%2==0?22:34)+Range(rng,-2,2);
                        float size=Range(rng,.65f,1.18f)+energy*.13f;
                        if(pattern==3 && step==0){size=1.35f;height=36;}
                        if(hasLow)size=Mathf.Clamp(.55f+.47f*attack+.28f*localEnergy+Range(rng,-.06f,.06f),.55f,1.35f);
                        var color=Color.Lerp(primary,secondary,Range(rng,0,.8f));
                        result.Add(new FireworkCue{explosionTime=t,position=new Vector3(x,0,Range(rng,7,20)),height=height,size=size,style=style,color=color,
                            flightTime=Range(rng,1.05f,1.75f),drift=Range(rng,-3,3),seed=(uint)rng.Next(1,int.MaxValue),pattern=(hasLowTimes?"low-":"motif-")+pattern});
                    }
                }
            }
            // Add selected mid-frequency attacks between the low-rhythm cues.
            // Keep a minimum separation so accents remain legible and don't flood the scene.
            if(map.keyOnsets!=null && map.keyStrength!=null && map.keyEnergy!=null &&
               map.keyOnsets.Length==map.keyStrength.Length && map.keyOnsets.Length==map.keyEnergy.Length)
            {
                float lastKey=-10;
                for(int i=0;i<map.keyOnsets.Length;i++)
                {
                    float t=map.keyOnsets[i]+offset, strength=map.keyStrength[i], e=map.keyEnergy[i];
                    if(t<2 || t>duration-9 || strength<(e<.35f?.82f:.68f))continue;
                    float separation=e<.35f?1.3f:e>.65f?.48f:.8f;
                    if(t-lastKey<separation || result.Exists(c=>Mathf.Abs(c.explosionTime-t)<.25f))continue;
                    int style=previousStyle==1?3:1;previousStyle=style;
                    result.Add(new FireworkCue { explosionTime=t, position=new Vector3(Range(rng,-22,22),0,12),
                        height=Range(rng,24,37),size=Mathf.Clamp(.52f+.32f*strength+.22f*e,.55f,1.15f),
                        style=style,color=Color.Lerp(palette[(int)(t/24)%palette.Length],Color.white,.3f),
                        flightTime=Range(rng,1.05f,1.5f),drift=Range(rng,-2,2),seed=(uint)rng.Next(1,int.MaxValue),pattern="keyboard-accent" });
                    lastKey=t;
                }
            }
            // Three different forms on one measured final beat, at different heights.
            int last=Array.FindLastIndex(map.beats,t=>t+offset<=duration-6.5f);
            if(last>=0)
                for(int j=0;j<3;j++)result.Add(new FireworkCue{explosionTime=map.beats[last]+offset,position=new Vector3((j-1)*20,0,12+j*3),height=j==1?38:26,
                    flightTime=1.4f+j*.1f,style=j==1?2:j==0?0:3,color=new Color(1,.65f+j*.08f,.25f),size=j==1?1.35f:1,seed=(uint)(seed+j+1),pattern="finale"});
            result.Sort((a,b)=>(a.explosionTime-a.flightTime).CompareTo(b.explosionTime-b.flightTime));
            return result;
        }
        static float Range(System.Random r,float min,float max)=>min+(max-min)*(float)r.NextDouble();
    }
}
