using System;
using System.Collections.Generic;

namespace RealKills
{
    internal sealed class Fracture
    {
        internal readonly int Width, Height, Initial;
        internal readonly bool[] Solid;
        internal readonly bool[] Cut;
        internal int Remaining;
        internal bool Detached;
        readonly Random random;

        internal Fracture(int width, int height, bool[] shape, int seed)
        {
            Width = width;
            Height = height;
            Solid = shape;
            Cut = new bool[shape.Length];
            random = new Random(seed);
            foreach (bool cell in shape) if (cell) Initial++;
            Remaining = Initial;
        }

        internal struct Rect
        {
            internal int X, Y, W, H;
        }

        internal List<Rect> Rectangles(bool[] cells)
        {
            var result = new List<Rect>();
            for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width;)
            {
                if (!cells[y * Width + x]) { x++; continue; }
                int start = x;
                while (x < Width && cells[y * Width + x]) x++;
                var r = new Rect { X = start, Y = y, W = x - start, H = 1 };
                int j = result.Count - 1;
                while (j >= 0)
                {
                    Rect above = result[j];
                    if (above.X == start && above.W == r.W && above.Y + above.H == y)
                    {
                        above.H++;
                        result[j] = above;
                        break;
                    }
                    j--;
                }
                if (j < 0) result.Add(r);
            }
            return result;
        }

        int Neighbour(int i, int d)
        {
            switch (d)
            {
                case 0: return i % Width == 0 ? -1 : i - 1;
                case 1: return i % Width == Width - 1 ? -1 : i + 1;
                case 2: return i < Width ? -1 : i - Width;
                default: return i + Width < Solid.Length ? i + Width : -1;
            }
        }

        int Nearest(float x, float y)
        {
            int best = -1;
            float min = float.MaxValue;
            for (int i = 0; i < Solid.Length; i++)
            {
                if (!Solid[i]) continue;
                float a = i % Width + .5f - x, b = i / Width + .5f - y;
                float sq = a * a + b * b;
                if (sq < min) { min = sq; best = i; }
            }
            return best;
        }

        void KeepConnected(float neckX, float neckY, bool anchored)
        {
            if (Remaining == 0) return;
            int root = -1;
            if (anchored)
            {
                root = Nearest(neckX, neckY);
                float ax = root % Width + .5f - neckX, ay = root / Width + .5f - neckY;
                if (ax * ax + ay * ay > Initial * .037f) Detached = true;
            }
            var visited = new bool[Solid.Length];
            var kept = new List<int>();
            var queue = new Queue<int>();
            for (int start = 0; start < Solid.Length; start++)
            {
                if (!Solid[start] || visited[start]) continue;
                var island = new List<int>();
                queue.Enqueue(start);
                visited[start] = true;
                while (queue.Count > 0)
                {
                    int i = queue.Dequeue();
                    island.Add(i);
                    for (int d = 0; d < 4; d++)
                    {
                        int n = Neighbour(i, d);
                        if (n < 0 || !Solid[n] || visited[n]) continue;
                        visited[n] = true;
                        queue.Enqueue(n);
                    }
                }
                if (anchored && !Detached && island.Contains(root) && island.Count >= Initial * .125f)
                {
                    kept = island;
                    break;
                }
                if (island.Count > kept.Count) kept = island;
            }
            if (anchored && !kept.Contains(root)) Detached = true;
            Array.Clear(Solid, 0, Solid.Length);
            foreach (int i in kept) Solid[i] = true;
            Remaining = kept.Count;
        }

        internal List<List<int>> Hit(float x, float y, float dx, float dy,
            float neckX, float neckY, float damage, float force, int desiredPieces = 0, bool anchored = true)
        {
            var parts = new List<List<int>>();
            if (Remaining == 0 || damage <= 0) return parts;
            var before = new bool[Solid.Length];
            Array.Copy(Solid, before, Solid.Length);
            int entry = Nearest(x, y);
            x = entry % Width + .5f;
            y = entry / Width + .5f;
            float scale = (float)Math.Sqrt(Initial) / 10f;
            float intensity = Math.Min(1f, Math.Max(0f,
                (damage - 9f) / 26f + (force - .15f) * .75f));
            bool burst = force >= .85f || damage >= 80f;
            float depth = scale * (1.35f + intensity * 7.65f);
            float radius = scale * (.85f + 2.1f * intensity);
            float bias = (float)(random.NextDouble() - .5) * intensity * .6f;
            for (int i = 0; i < Solid.Length; i++)
            {
                if (!Solid[i]) continue;
                float a = i % Width + .5f - x, b = i / Width + .5f - y;
                float along = dx * a + dy * b;
                float across = dy * a - dx * b + bias * along;
                float noise = (float)(random.NextDouble() - .5) * scale * (.65f + intensity);
                float reach = radius + Math.Max(0, along) * intensity * .27f;
                if (burst || i == entry || (along >= -radius * .65f && along <= depth + noise &&
                    Math.Abs(across) <= reach + noise && along * along / (depth * depth)
                    + .55f * across * across / (reach * reach) < 1.12f))
                {
                    Solid[i] = false;
                    Remaining--;
                }
            }
            KeepConnected(neckX, neckY, anchored);
            if (Remaining < Initial * .125f)
            {
                Array.Clear(Solid, 0, Solid.Length);
                Remaining = 0;
            }
            var loose = new List<int>();
            for (int i = 0; i < Solid.Length; i++)
            {
                if (!before[i] || Solid[i]) continue;
                loose.Add(i);
                for (int d = 0; d < 4; d++)
                {
                    int n = Neighbour(i, d);
                    if (n >= 0 && Solid[n]) Cut[n] = true;
                }
            }

            int target = Math.Max(3, Initial / (desiredPieces > 0 ? desiredPieces : burst ? 13 : 8));
            while (loose.Count > 0)
            {
                int size = random.Next(Math.Max(2, target / 2), 2 * target + 1);
                int seed = loose[random.Next(loose.Count)];
                var frontier = new List<int> { seed };
                var piece = new List<int>();
                while (frontier.Count > 0 && piece.Count < size)
                {
                    int k = random.Next(frontier.Count);
                    int i = frontier[k];
                    frontier.RemoveAt(k);
                    if (!before[i] || Solid[i]) continue;
                    before[i] = false;
                    loose.Remove(i);
                    piece.Add(i);
                    for (int d = 0; d < 4; d++)
                    {
                        int n = Neighbour(i, d);
                        if (n >= 0 && before[n] && !Solid[n]) frontier.Add(n);
                    }
                }
                parts.Add(piece);
            }
            return parts;
        }
    }
}
