using System;
using System.Collections.Generic;

namespace RealKills
{
    internal sealed class BrainTissue
    {
        internal readonly Fracture Cells;
        internal bool Released;

        int lostAtLastFatalHit;

        internal bool ConsumeFatalDamage()
        {
            int lost = Cells.Initial - Cells.Remaining;
            int freshLoss = lost - lostAtLastFatalHit;
            if (freshLoss <= 0 || (Cells.Remaining > 0 && freshLoss * 100 < Cells.Initial * 20))
                return false;

            lostAtLastFatalHit = lost;
            return true;
        }

        internal BrainTissue(Fracture skull, int seed)
        {
            int w = skull.Width, h = skull.Height;
            bool[] mask = new bool[w * h];
            for (int i = 0; i < mask.Length; i++)
            {
                float x = (i % w + .5f) / w - .5f;
                float y = (i / w + .5f) / h;
                float side = (Math.Abs(x) - .125f) / .245f;
                float up = (y - .637f) / .245f;
                mask[i] = side * side + up * up <= 1f;
            }
            Cells = new Fracture(w, h, mask, seed);
            Released = !Contained(skull);
        }

        bool Contained(Fracture skull)
        {
            int covered = 0;
            for (int i = 0; i < Cells.Solid.Length; i++)
                if (Cells.Solid[i] && skull.Solid[i]) covered++;
            return Cells.Remaining > 0 && covered * 2 >= Cells.Remaining;
        }

        internal List<List<int>> Hit(Fracture skull, float x, float y, float dx, float dy,
            float damage, float force, bool direct)
        {
            var parts = new List<List<int>>();
            if (Released) return parts;
            int w = Cells.Width;
            int entry = -1;
            float nearest = float.MaxValue;
            float radius = Math.Max(.7f, w * .06f);
            for (int i = 0; i < Cells.Solid.Length; i++)
            {
                if (!Cells.Solid[i] || skull.Solid[i]) continue;
                float a = i % w + .5f - x, b = i / w + .5f - y;
                float along = a * dx + b * dy;
                if (along < -radius || Math.Abs(a * dy - b * dx) > radius) continue;
                float dist = a * a + b * b;
                if (dist < nearest) { nearest = dist; entry = i; }
            }
            bool burst = skull.Remaining == 0;
            bool shallow = !direct && damage < 11f && force < .22f;
            if ((entry >= 0 && !shallow) || burst)
            {
                float tx = entry < 0 ? x : entry % w + .5f;
                float ty = entry < 0 ? y : entry / w + .5f;
                parts = Cells.Hit(tx, ty, dx, dy, 0, 0,
                    burst ? 100f : damage * (direct ? 1f : .76f), force, burst ? 6 : 5, false);
            }
            if (!Contained(skull))
            {
                Released = true;
                if (Cells.Remaining > 0)
                {
                    var rest = new List<int>();
                    for (int i = 0; i < Cells.Solid.Length; i++)
                        if (Cells.Solid[i]) rest.Add(i);
                    parts.Add(rest);
                    Array.Clear(Cells.Solid, 0, Cells.Solid.Length);
                    Cells.Remaining = 0;
                }
            }
            return parts;
        }
    }
}
