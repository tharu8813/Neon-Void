using System.Collections.Generic;
using NeonVoid.Core;
using NeonVoid.Presentation;
using UnityEngine;

namespace NeonVoid.Combat.Projectiles
{
    /// <summary>Only laser art is pooled; damage remains synchronous.</summary>
    [DisallowMultipleComponent]
    public sealed class LaserVisualPool : MonoBehaviour
    {
        public const int MaxRetained=32;
        private readonly Stack<LaserBeam> _idle=new Stack<LaserBeam>();
        public int CreatedCount {get;private set;}
        public int ReusedCount {get;private set;}
        public int RetainedCount=>_idle.Count;
        internal bool IsRetained(LaserBeam beam) => _idle.Contains(beam);
        internal void Take(SimulationRunner runner,Vector3 position,Quaternion rotation,Vector3 size,float radius,Material fallback)
        {
            LaserBeam beam=null;
            while(_idle.Count>0 && beam==null) beam=_idle.Pop();
            if(beam==null)
            {
                var go=GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name="NV Laser";
                CombatSurfaceVisual.RemovePrimitiveCollider(go);
                beam=go.AddComponent<LaserBeam>();
                beam.transform.SetParent(transform,true);
                CreatedCount++;
            }
            else ReusedCount++;
            var t=beam.transform;
            t.SetPositionAndRotation(position,rotation);
            t.localScale=Vector3.one;
            Vector3 scale=t.lossyScale;
            t.localScale=new Vector3(size.x/Mathf.Max(0.0001f,Mathf.Abs(scale.x)),
                size.y/Mathf.Max(0.0001f,Mathf.Abs(scale.y)),size.z/Mathf.Max(0.0001f,Mathf.Abs(scale.z)));
            if(fallback!=null) beam.GetComponent<Renderer>().sharedMaterial=fallback;
            beam.gameObject.SetActive(true);
            beam.Arm(this,runner,radius);
        }
        internal void Return(LaserBeam beam)
        {
            if(beam==null || !beam.gameObject.activeSelf) return;
            beam.gameObject.SetActive(false);
            if(_idle.Count<MaxRetained) _idle.Push(beam);
            else Destroy(beam.gameObject);
        }
    }
}
