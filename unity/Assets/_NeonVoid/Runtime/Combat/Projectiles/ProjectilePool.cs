using System.Collections.Generic;
using NeonVoid.Core;
using NeonVoid.Presentation;
using UnityEngine;

namespace NeonVoid.Combat.Projectiles
{
    /// <summary>Runner-owned ordinary shot pool. Retention cap is not an active shot cap:
    /// overload creates more shots, and excess returned objects are destroyed.</summary>
    [DisallowMultipleComponent]
    public sealed class ProjectilePool : MonoBehaviour
    {
        public const int MaxRetained = 128;
        private readonly Stack<CombatProjectile> _idle = new Stack<CombatProjectile>();
        private SimulationRunner _runner;
        public int CreatedCount { get; private set; }
        public int ReusedCount { get; private set; }
        public int RetainedCount => _idle.Count;
        internal bool IsRetained(CombatProjectile shot) => _idle.Contains(shot);

        public static CombatProjectile Rent(SimulationRunner runner,string shotName,Vector3 position,
            float diameter,Material fallback)
        {
            if(runner==null)
            {
                var loose=Create(shotName,position,diameter,fallback);
                return loose;
            }
            var pool=runner.GetComponent<ProjectilePool>();
            if(pool==null) pool=runner.gameObject.AddComponent<ProjectilePool>();
            pool._runner=runner;
            return pool.Take(shotName,position,diameter,fallback);
        }

        private static CombatProjectile Create(string shotName,Vector3 position,float diameter,Material fallback)
        {
            var orb=GameObject.CreatePrimitive(PrimitiveType.Sphere);
            orb.name=shotName;
            orb.transform.position=position;
            orb.transform.localScale=Vector3.one*diameter;
            CombatSurfaceVisual.RemovePrimitiveCollider(orb);
            if(fallback!=null) orb.GetComponent<Renderer>().sharedMaterial=fallback;
            return orb.AddComponent<CombatProjectile>();
        }

        private CombatProjectile Take(string shotName,Vector3 position,float diameter,Material fallback)
        {
            CombatProjectile shot=null;
            while(_idle.Count>0 && shot==null) shot=_idle.Pop();
            if(shot==null)
            {
                shot=Create(shotName,position,diameter,fallback);
                shot.transform.SetParent(transform,true);
                shot.BindPool(this,_runner);
                CreatedCount++;
            }
            else
            {
                ReusedCount++;
                shot.name=shotName;
                shot.transform.position=position;
                shot.transform.rotation=Quaternion.identity;
                shot.transform.localScale=Vector3.one;
                // Preserve world scale even when the runner is not at unit scale.
                Vector3 scale=shot.transform.lossyScale;
                shot.transform.localScale=new Vector3(diameter/Mathf.Max(0.0001f,Mathf.Abs(scale.x)),
                    diameter/Mathf.Max(0.0001f,Mathf.Abs(scale.y)),diameter/Mathf.Max(0.0001f,Mathf.Abs(scale.z)));
                if(fallback!=null) shot.GetComponent<Renderer>().sharedMaterial=fallback;
                shot.gameObject.SetActive(true);
            }
            return shot;
        }

        internal void Return(CombatProjectile shot)
        {
            if(shot==null || !shot.gameObject.activeSelf) return;
            shot.gameObject.SetActive(false);
            if(_idle.Count<MaxRetained) _idle.Push(shot);
            else Destroy(shot.gameObject);
        }
    }
}
