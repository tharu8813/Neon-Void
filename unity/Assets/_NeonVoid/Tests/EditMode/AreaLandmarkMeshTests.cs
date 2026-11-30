using System.Collections.Generic;
using NeonVoid.Missions;
using NeonVoid.Missions.Generation;
using NeonVoid.Presentation;
using NUnit.Framework;
using UnityEngine;

namespace NeonVoid.Tests
{
    public sealed class AreaLandmarkMeshTests
    {
        [Test]
        public void SelectionIsBoundedStableAndNeverOnWalkableCells()
        {
            var grid = new AreaGrid(30, 30);
            grid.CarveRoom(new AreaRoom(2, 2, 25, 25));
            int before = grid.WalkableCount;
            var a = AreaLandmarkMesh.SelectCells(grid);
            var b = AreaLandmarkMesh.SelectCells(grid);
            Assert.AreEqual(AreaLandmarkMesh.MaxLandmarks, a.Count);
            CollectionAssert.AreEqual(a,b);
            Assert.AreEqual(a.Count, new HashSet<AreaCell>(a).Count);
            foreach (var c in a)
            {
                Assert.IsTrue(grid.InBounds(c));
                Assert.IsFalse(grid.IsWalkable(c));
                Assert.IsTrue(AreaTerrain.TouchesFloor(grid,c));
            }
            Assert.AreEqual(before, grid.WalkableCount);
        }

        [Test]
        public void EmptyGridHasNoLandmarks()
        {
            Assert.IsEmpty(AreaLandmarkMesh.SelectCells(new AreaGrid(5,5)));
        }

        [Test]
        public void CorridorDetailsAreDeterministicBoundedAndNeverPaintBlockedOrReservedCells()
        {
            foreach (HardwareId hardware in HardwareIds.All)
            foreach (int size in new[] { 60, 100, 160 })
            {
                Assert.IsTrue(AreaGenerator.TryGenerate(new AreaSpec(hardware, 11u, 3).AtSize(size),
                    out AreaLayout layout, out string failure), failure);
                int before = layout.Grid.WalkableCount;
                string receipt = layout.ReceiptLine();
                var reserved = new HashSet<AreaCell>(layout.Hazards)
                    { layout.Start, layout.Boss, layout.Purification, layout.Extraction };
                foreach (var objective in layout.Objectives) reserved.Add(objective);
                Mesh a = AreaLandmarkMesh.BuildCorridorDetails(layout);
                Mesh b = AreaLandmarkMesh.BuildCorridorDetails(layout);
                try
                {
                    Assert.Greater(a.vertexCount, 0, hardware.ToString());
                    Assert.LessOrEqual(a.vertexCount, AreaLandmarkMesh.MaxCorridorVertices);
                    CollectionAssert.AreEqual(a.vertices, b.vertices);
                    CollectionAssert.AreEqual(a.triangles, b.triangles);
                    Assert.AreEqual(a.vertexCount, a.colors.Length);
                    foreach (Vector3 v in a.vertices)
                    {
                        var cell = new AreaCell(Mathf.FloorToInt(v.x / layout.CellSizeUnits),
                            Mathf.FloorToInt(v.z / layout.CellSizeUnits));
                        Assert.IsTrue(layout.Grid.IsWalkable(cell), cell.ToString());
                        Assert.IsFalse(reserved.Contains(cell), cell.ToString());
                        Assert.That(v.y, Is.InRange(0.001f, 0.02f));
                    }
                    Assert.AreEqual(before, layout.Grid.WalkableCount);
                    Assert.AreEqual(receipt, layout.ReceiptLine());
                }
                finally { Object.DestroyImmediate(a); Object.DestroyImmediate(b); }
            }
        }

        [Test]
        public void AllFiveMeshesStayWithinWallCapAndVertexBudget()
        {
            var vertexCounts = new HashSet<int>();
            foreach (HardwareId hardware in HardwareIds.All)
            {
                Assert.IsTrue(AreaGenerator.TryGenerate(new AreaSpec(hardware, 11u, 3),
                    out AreaLayout layout, out string failure), failure);
                var cells = AreaLandmarkMesh.SelectCells(layout.Grid);
                Assert.IsNotEmpty(cells);
                var cell = cells[0];
                var center = layout.WorldPositionOf(cell);
                Mesh mesh = AreaLandmarkMesh.Build(layout, 3f, new[] { cell });
                try
                {
                    Assert.Greater(mesh.vertexCount,0);
                    vertexCounts.Add(mesh.vertexCount);
                    Assert.AreEqual(mesh.vertexCount, mesh.colors.Length);
                    Assert.IsNotEmpty(mesh.triangles);
                    foreach (Vector3 vertex in mesh.vertices)
                    {
                        Assert.LessOrEqual(Mathf.Abs(vertex.x-center.x), layout.CellSizeUnits * 0.40f);
                        Assert.LessOrEqual(Mathf.Abs(vertex.z-center.z), layout.CellSizeUnits * 0.40f);
                        Assert.GreaterOrEqual(vertex.y, 3f);
                        Assert.LessOrEqual(vertex.y, 3.003f + Mathf.Min(2f,layout.CellSizeUnits)*0.24f);
                    }
                }
                finally { Object.DestroyImmediate(mesh); }

                Mesh full = AreaLandmarkMesh.Build(layout,3f,cells);
                try { Assert.LessOrEqual(full.vertexCount, AreaLandmarkMesh.MaxVertices); }
                finally { Object.DestroyImmediate(full); }
            }
            Assert.GreaterOrEqual(vertexCounts.Count, 4);
        }
    }
}
