using System.Collections;
using System.Collections.Generic;
using NeonVoid.Combat;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace NeonVoid.Tests.PlayModeTests
{
    public sealed class CombatPhysicsQueryTests
    {
        private readonly List<GameObject> _objects=new List<GameObject>();
        [TearDown] public void Cleanup()
        {
            foreach(var go in _objects) if(go!=null) Object.Destroy(go);
            _objects.Clear();
        }
        private Collider Place(Vector3 position,bool trigger=false)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _objects.Add(go);
            go.transform.position=position;
            go.transform.localScale=Vector3.one*0.2f;
            var col=go.GetComponent<Collider>();
            col.isTrigger=trigger;
            return col;
        }
        [UnityTest]
        public IEnumerator SaturatedOverlapMatchesFullQueryAndNestedLeaseKeepsOuterResults()
        {
            Vector3 center=new Vector3(1000f,1000f,1000f);
            for(int i=0;i<CombatPhysicsQuery.Capacity+5;i++) Place(center+Vector3.right*(i*0.25f));
            Place(center,true);
            Vector3 other=center+Vector3.up*30f;
            Collider isolated=Place(other);
            Physics.SyncTransforms();
            var expected=Physics.OverlapSphere(center,8f,~0,QueryTriggerInteraction.Ignore);
            Assert.AreEqual(CombatPhysicsQuery.Capacity+5,expected.Length);
            using(var outer=CombatPhysicsQuery.Overlap(center,8f))
            {
                Assert.IsTrue(outer.UsedFullQuery);
                var actual=new List<Collider>();
                for(int i=0;i<outer.Count;i++) actual.Add(outer.ColliderAt(i));
                CollectionAssert.AreEquivalent(expected,actual);
                using(var inner=CombatPhysicsQuery.Overlap(other,1f))
                {
                    Assert.AreEqual(1,inner.Count);
                    Assert.AreSame(isolated,inner.ColliderAt(0));
                    Assert.IsFalse(inner.UsedFullQuery);
                    for(int i=0;i<outer.Count;i++) Assert.AreSame(actual[i],outer.ColliderAt(i));
                }
            }
            using(var empty=CombatPhysicsQuery.Overlap(other+Vector3.up*30f,1f))
                Assert.AreEqual(0,empty.Count);
            yield return null;
        }
        [UnityTest]
        public IEnumerator SweepPreservesInitialOverlapAndSortsCompleteDenseResults()
        {
            Vector3 origin=new Vector3(2000f,2000f,2000f);
            Place(origin);
            for(int i=1;i<=CombatPhysicsQuery.Capacity+5;i++) Place(origin+Vector3.right*i);
            Place(origin+Vector3.right*2.5f,true);
            Physics.SyncTransforms();
            var expected=Physics.SphereCastAll(origin,0.25f,Vector3.right,30f,~0,QueryTriggerInteraction.Ignore);
            var expectedIds=new List<int>();
            foreach(var hit in expected) expectedIds.Add(hit.collider.GetInstanceID());
            using(var sweep=CombatPhysicsQuery.Sweep(origin,0.25f,Vector3.right,30f))
            {
                Assert.IsTrue(sweep.UsedFullQuery);
                Assert.AreEqual(expected.Length,sweep.Count);
                var actual=new List<int>();
                float previous=-1f;
                for(int i=0;i<sweep.Count;i++)
                {
                    var hit=sweep.HitAt(i);
                    Assert.GreaterOrEqual(hit.distance,previous);
                    previous=hit.distance;
                    actual.Add(hit.collider.GetInstanceID());
                }
                CollectionAssert.AreEquivalent(expectedIds,actual);
            }
            using(var dense=CombatPhysicsQuery.Sweep(origin-Vector3.right*2f,0.25f,Vector3.right,35f))
            {
                Assert.IsTrue(dense.UsedFullQuery);
                Assert.AreEqual(CombatPhysicsQuery.Capacity+6,dense.Count);
            }
            yield return null;
        }
    }
}
