using System.Collections.Generic;
using UnityEngine;

namespace NeonVoid.Presentation
{
    /// <summary>Original procedural low-poly vaccine silhouette; no imported assets or colliders.</summary>
    public static class VaccineVisualMesh
    {
        public static Mesh Body()
        {
            var g = new Geometry();
            Color shell = new Color(0.11f,0.29f,0.38f);
            Color cyan = new Color(0.34f,0.88f,0.95f);
            Color pale = new Color(0.80f,0.98f,1f);
            g.Ring(0.25f,0.40f,-0.48f,-0.24f,8,shell);
            g.Ring(0.40f,0.44f,-0.24f,0.14f,8,shell);
            g.Ring(0.44f,0.26f,0.14f,0.43f,8,cyan);
            g.Ring(0.26f,0.18f,0.43f,0.52f,8,pale);
            g.Box(new Vector3(-0.32f,-0.10f,0),new Vector3(0.20f,0.24f,0.56f),cyan);
            g.Box(new Vector3(0.32f,-0.10f,0),new Vector3(0.20f,0.24f,0.56f),cyan);
            g.Box(new Vector3(0,0.24f,-0.26f),new Vector3(0.21f,0.13f,0.10f),pale);
            return g.ToMesh("Vaccine armored shell");
        }

        public static Mesh Weapon()
        {
            var g = new Geometry();
            Color dark = new Color(0.10f,0.18f,0.27f);
            Color cyan = new Color(0.30f,0.78f,0.92f);
            g.Box(new Vector3(0,0,0.43f),new Vector3(0.24f,0.21f,0.32f),dark);
            g.Box(new Vector3(-0.10f,0,0.72f),new Vector3(0.10f,0.13f,0.40f),cyan);
            g.Box(new Vector3(0.10f,0,0.72f),new Vector3(0.10f,0.13f,0.40f),cyan);
            g.Box(new Vector3(0,0.10f,0.47f),new Vector3(0.08f,0.05f,0.23f),Color.white);
            return g.ToMesh("Vaccine dual rail weapon");
        }

        private sealed class Geometry
        {
            private readonly List<Vector3> _v = new List<Vector3>();
            private readonly List<Color> _c = new List<Color>();
            private readonly List<int> _i = new List<int>();
            private void Add(Vector3 p, Color c) { _v.Add(p); _c.Add(c); }
            private void Tri(Vector3 a,Vector3 b,Vector3 c,Color color)
            {
                int n=_v.Count; Add(a,color); Add(b,color); Add(c,color);
                _i.Add(n); _i.Add(n+1); _i.Add(n+2);
            }
            private void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color color)
            {
                Tri(a,b,c,color); Tri(a,c,d,color);
            }
            private static Color Shade(Color c,float s) => new Color(c.r*s,c.g*s,c.b*s,1f);

            public void Ring(float r0,float r1,float y0,float y1,int count,Color color)
            {
                for (int i=0;i<count;i++)
                {
                    float a=2f*Mathf.PI*i/count, b=2f*Mathf.PI*(i+1)/count;
                    Vector3 p=new Vector3(Mathf.Cos(a)*r0,y0,Mathf.Sin(a)*r0);
                    Vector3 q=new Vector3(Mathf.Cos(b)*r0,y0,Mathf.Sin(b)*r0);
                    Vector3 t=new Vector3(Mathf.Cos(a)*r1,y1,Mathf.Sin(a)*r1);
                    Vector3 u=new Vector3(Mathf.Cos(b)*r1,y1,Mathf.Sin(b)*r1);
                    Quad(p,t,u,q,Shade(color,i%2==0?0.76f:0.92f));
                    Tri(new Vector3(0,y1,0),u,t,color);
                    Tri(new Vector3(0,y0,0),p,q,Shade(color,0.55f));
                }
            }

            public void Box(Vector3 center,Vector3 size,Color color)
            {
                Vector3 a=center-size*0.5f,b=center+size*0.5f;
                var p0=new Vector3(a.x,a.y,a.z); var p1=new Vector3(a.x,a.y,b.z);
                var p2=new Vector3(b.x,a.y,b.z); var p3=new Vector3(b.x,a.y,a.z);
                var p4=new Vector3(a.x,b.y,a.z); var p5=new Vector3(a.x,b.y,b.z);
                var p6=new Vector3(b.x,b.y,b.z); var p7=new Vector3(b.x,b.y,a.z);
                Quad(p4,p5,p6,p7,color); Quad(p3,p2,p1,p0,Shade(color,0.45f));
                Quad(p0,p1,p5,p4,Shade(color,0.68f)); Quad(p1,p2,p6,p5,Shade(color,0.82f));
                Quad(p2,p3,p7,p6,Shade(color,0.68f)); Quad(p3,p0,p4,p7,Shade(color,0.82f));
            }

            public Mesh ToMesh(string name)
            {
                var mesh=new Mesh {name=name};
                mesh.SetVertices(_v); mesh.SetColors(_c); mesh.SetTriangles(_i,0);
                mesh.RecalculateBounds(); return mesh;
            }
        }
    }
}
