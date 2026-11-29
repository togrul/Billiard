using System.IO;
using Kiy.Core;
using NUnit.Framework;
using UnityEngine;

namespace Kiy.Tests
{
    public class GoldenShotsTests
    {
        /// <summary>Unity's runtime must reproduce the hashes the .NET server produced, bit for bit.</summary>
        [Test]
        public void Golden_shots_reproduce_inside_Unity()
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "shared", "golden", Golden.FileName));
            int count = 0;
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                var g = Golden.Parse(line);
                Assert.AreEqual(g.hash, Golden.Run(g.shot), "golden shot changed: " + line);
                count++;
            }
            Assert.Greater(count, 10);
        }

        [Test]
        public void Table_mesh_is_built_from_the_physics_table()
        {
            TableSpec spec = TableSpec.Game();
            Assert.AreEqual(6, spec.Pockets.Length);
            Assert.AreEqual(20, spec.Cushions.Length);
            Assert.AreEqual(0.46f, spec.HalfWidth.ToFloat(), 1e-5f);
        }
    }
}
