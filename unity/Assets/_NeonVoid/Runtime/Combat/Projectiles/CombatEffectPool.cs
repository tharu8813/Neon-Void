using System.Collections.Generic;
using NeonVoid.Combat.Skills;
using NeonVoid.Core;
using NeonVoid.Presentation;
using UnityEngine;

namespace NeonVoid.Combat.Projectiles
{
    /// <summary>Runner-owned independent pools. Normal completion returns an object;
    /// externally disabled/destroyed effects are not reused. No active-count cap.</summary>
    [DisallowMultipleComponent]
    public sealed class CombatEffectPool : MonoBehaviour
    {
        public const int MaxRetainedPerKind=32;
        private readonly Stack<BoomerangProjectile> _discs=new Stack<BoomerangProjectile>();
        private readonly Stack<PersistentDamageField> _fields=new Stack<PersistentDamageField>();
        public int RetainedBoomerangs=>_discs.Count;
        public int RetainedFields=>_fields.Count;

        /// <summary>Retire the runner-owned transient combat objects at a world boundary.
        /// Called outside combat receiver execution by the area/hub directors. Idle pool
        /// entries stay retained; normal despawn paths release callbacks and tick registrations.
        /// No scene-wide search or per-frame allocation.</summary>
        public static void ClearActiveForTransition(SimulationRunner runner)
        {
            if (runner == null) return;
            foreach (var shot in runner.GetComponentsInChildren<CombatProjectile>())
                if (shot.gameObject.activeInHierarchy) shot.CancelForTransition();
            foreach (var disc in runner.GetComponentsInChildren<BoomerangProjectile>())
                if (disc.gameObject.activeInHierarchy) disc.CancelForTransition();
            foreach (var field in runner.GetComponentsInChildren<PersistentDamageField>())
                if (field.gameObject.activeInHierarchy) field.CancelForTransition();
            foreach (var beam in runner.GetComponentsInChildren<LaserBeam>())
                if (beam.gameObject.activeInHierarchy) beam.CancelForTransition();
        }
        private static CombatEffectPool For(SimulationRunner runner)
        {
            if(runner==null) return null;
            var pool=runner.GetComponent<CombatEffectPool>();
            return pool!=null?pool:runner.gameObject.AddComponent<CombatEffectPool>();
        }
        private static T Create<T>() where T:Component
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            CombatSurfaceVisual.RemovePrimitiveCollider(go);
            return go.AddComponent<T>();
        }
        private static T Take<T>(Stack<T> idle) where T:Component
        {
            while(idle.Count>0)
            {
                var item=idle.Pop();
                if(item!=null) return item;
            }
            return Create<T>();
        }
        private static void Place(Component effect,CombatEffectPool pool,string name,Vector3 position,Vector3 size,Material material)
        {
            var t=effect.transform;
            t.SetParent(pool!=null?pool.transform:null,false);
            effect.name=name;
            t.SetPositionAndRotation(position,Quaternion.identity);
            t.localScale=Vector3.one;
            Vector3 scale=t.lossyScale;
            t.localScale=new Vector3(size.x/Mathf.Max(0.0001f,Mathf.Abs(scale.x)),
                size.y/Mathf.Max(0.0001f,Mathf.Abs(scale.y)),size.z/Mathf.Max(0.0001f,Mathf.Abs(scale.z)));
            if(material!=null) effect.GetComponent<Renderer>().sharedMaterial=material;
            effect.gameObject.SetActive(true);
        }
        public static BoomerangProjectile RentBoomerang(SimulationRunner runner,Vector3 position,Material material)
        {
            var pool=For(runner);
            var disc=pool!=null?Take(pool._discs):Create<BoomerangProjectile>();
            Place(disc,pool,"NV Boomerang",position,new Vector3(0.5f,0.06f,0.5f),material);
            disc.BindPool(pool,runner);
            return disc;
        }
        public static PersistentDamageField RentField(SimulationRunner runner,string name,Vector3 position,float radius,Material material)
        {
            var pool=For(runner);
            var field=pool!=null?Take(pool._fields):Create<PersistentDamageField>();
            Place(field,pool,name,position,new Vector3(radius*2f,0.02f,radius*2f),material);
            field.BindPool(pool,runner);
            return field;
        }
        internal void Return(BoomerangProjectile disc)=>ReturnTo(disc,_discs);
        internal void Return(PersistentDamageField field)=>ReturnTo(field,_fields);
        private static void ReturnTo<T>(T item,Stack<T> idle) where T:Component
        {
            if(item==null || !item.gameObject.activeSelf) return;
            item.gameObject.SetActive(false);
            if(idle.Count<MaxRetainedPerKind) idle.Push(item);
            else Destroy(item.gameObject);
        }
    }
}
