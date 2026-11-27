using System.Collections.Generic;
using UnityEngine;

namespace NightRun
{
    // Stylized, time-limited light streaks on the water, driven by actual burst cues.
    public class WaterReflection : MonoBehaviour
    {
        public Material material;
        class Glint { public GameObject go; public MaterialPropertyBlock block; public Color color; public float born; }
        readonly List<Glint> glints = new List<Glint>();
        NightRunShow show;
        void Awake() { show=GetComponent<NightRunShow>(); }
        public void Flash(Vector3 burst, Color color)
        {
            if(!material || !show) return;
            for(int i=0;i<26;i++)
            {
                var go=GameObject.CreatePrimitive(PrimitiveType.Quad);
                go.name="Firework reflection";
                go.transform.SetParent(transform);
                float depth=Random.Range(-8f,68f);
                float spread=Mathf.Lerp(5.5f,1.5f,Mathf.InverseLerp(-8f,68f,depth));
                go.transform.position=new Vector3(burst.x*.65f+Random.Range(-spread,spread),.025f+i*.001f,depth);
                go.transform.rotation=Quaternion.Euler(90,0,0);
                go.transform.localScale=new Vector3(Random.Range(1.2f,5.5f),Random.Range(.18f,.7f),1);
                var collider=go.GetComponent<Collider>(); if(collider) Destroy(collider);
                var renderer=go.GetComponent<Renderer>();renderer.sharedMaterial=material;
                var block=new MaterialPropertyBlock();
                glints.Add(new Glint{go=go,block=block,color=color,born=show.Playhead});
            }
        }
        void Update()
        {
            if(!show) return;
            for(int i=glints.Count-1;i>=0;i--)
            {
                var g=glints[i];float age=show.Playhead-g.born;
                if(age>=2.8f){Destroy(g.go);glints.RemoveAt(i);continue;}
                var c=g.color;c.a=Mathf.Clamp01((1-age/2.8f)*.7f)*BeatChoreography.SeamFade(g.born,show.Playhead);
                g.block.SetColor("_Color",c);g.go.GetComponent<Renderer>().SetPropertyBlock(g.block);
            }
        }
        public void Clear(){foreach(var g in glints)if(g.go)Destroy(g.go);glints.Clear();}
    }
}
