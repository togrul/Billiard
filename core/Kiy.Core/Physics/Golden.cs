using System;
using System.Globalization;
using System.IO;

namespace Kiy.Core
{
    /// <summary>
    /// Golden shots: break shots with known final hashes, stored in shared/golden/shots.txt.
    /// The .NET tests and the Unity tests both replay them; a difference means the server and
    /// the phones no longer agree. Line format: angle power spinX spinY hash(hex).
    /// </summary>
    public static class Golden
    {
        public const string FileName = "shots.txt";

        public static ulong Run(Shot shot)
        {
            TableSpec table = TableSpec.Game();
            PhysicsParams p = PhysicsParams.Pool();
            var sim = new ShotSim(table, p, Rack.EightBall(table, p));
            sim.Strike(shot);
            sim.RunToRest();
            return sim.Hash();
        }

        public static string Format(Shot s, ulong hash)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0} {1} {2} {3} {4:x16}", s.Angle, s.Power, s.SpinX, s.SpinY, hash);
        }

        public static (Shot shot, ulong hash) Parse(string line)
        {
            string[] f = line.Split(' ');
            var shot = new Shot(int.Parse(f[0], CultureInfo.InvariantCulture), int.Parse(f[1], CultureInfo.InvariantCulture),
                int.Parse(f[2], CultureInfo.InvariantCulture), int.Parse(f[3], CultureInfo.InvariantCulture));
            return (shot, ulong.Parse(f[4], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        }

        /// <summary>Walks up from the current directory to find shared/golden/shots.txt.</summary>
        public static string FindFile()
        {
            string dir = Directory.GetCurrentDirectory();
            for (int i = 0; i < 10 && dir != null; i++)
            {
                string candidate = Path.Combine(dir, "shared", "golden", FileName);
                if (File.Exists(candidate)) return candidate;
                dir = Path.GetDirectoryName(dir);
            }
            throw new FileNotFoundException("shared/golden/" + FileName + " not found above " + Directory.GetCurrentDirectory());
        }
    }
}
