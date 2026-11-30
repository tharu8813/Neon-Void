using NeonVoid.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace NeonVoid.Tests
{
    public sealed class VaccineVisualMeshTests
    {
        [Test]
        public void BodyAndWeaponHaveSeparateBoundedColoredGeometry()
        {
            Mesh body=VaccineVisualMesh.Body();
            Mesh weapon=VaccineVisualMesh.Weapon();
            try
            {
                Assert.Greater(body.vertexCount,0);
                Assert.Greater(weapon.vertexCount,0);
                Assert.Less(body.vertexCount,1000);
                Assert.Less(weapon.vertexCount,500);
                Assert.AreEqual(body.vertexCount,body.colors.Length);
                Assert.AreEqual(weapon.vertexCount,weapon.colors.Length);
                Assert.Less(body.bounds.extents.x,0.5f);
                Assert.Less(body.bounds.extents.y,0.6f);
                Assert.LessOrEqual(weapon.bounds.max.z,1f);
                Assert.Greater(weapon.bounds.max.z,0.8f);
                Assert.AreNotSame(body,weapon);
            }
            finally
            {
                Object.DestroyImmediate(body);
                Object.DestroyImmediate(weapon);
            }
        }
    }
}
