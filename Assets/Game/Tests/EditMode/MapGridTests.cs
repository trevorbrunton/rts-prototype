using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace RTS.Tests
{
    public class MapGridTests
    {
        [Test]
        public void ReusedPathIsEmptyWhenTheStartHasNoFreeCell()
        {
            var grid = new MapGrid(32, 32);
            var path = new List<Vector3>();
            var start = new Vector3(1.5f, 0f, 1.5f);
            var goal = new Vector3(30.5f, 0f, 30.5f);
            grid.FindPath(start, goal, path);
            CollectionAssert.AreEqual(new[] { goal }, path);

            grid.FindPath(new Vector3(-50, 0, -50), goal, path);
            Assert.IsEmpty(path);
            grid.SetRect(0, 0, 32, 32, 1);
            grid.FindPath(start, start, path);
            Assert.IsEmpty(path);
        }

        [Test]
        public void OffMapGroundOrderStopsAtTheMapEdge()
        {
            var grid = new MapGrid(20, 20);
            var path = new List<Vector3>();
            grid.FindPath(new Vector3(10.5f, 0, 10.5f), new Vector3(80, 0, 10.5f), path);
            Assert.AreEqual(new Vector3(19.5f, 0, 10.5f), path[path.Count - 1]);
        }

        [Test]
        public void LaterSearchLeavesAnotherUnitsDetourIntact()
        {
            var grid = new MapGrid(24, 24);
            grid.SetRect(10, 0, 1, 12, 1);
            var start = new Vector3(2.5f, 0, 2.5f);
            var goal = new Vector3(20.5f, 0, 2.5f);
            var first = new List<Vector3>();
            var second = new List<Vector3>();
            grid.FindPath(start, goal, first);
            Assert.Greater(first.Count, 1);
            Assert.AreEqual(goal, first[first.Count - 1]);
            var expected = first.ToArray();
            grid.FindPath(goal, start, second);
            CollectionAssert.AreEqual(expected, first);
            Assert.AreEqual(start, second[second.Count - 1]);
        }
    }
}
