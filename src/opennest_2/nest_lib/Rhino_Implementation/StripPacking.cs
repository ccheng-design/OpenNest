using System;
using System.Collections.Generic;
using System.Linq;

namespace nest_lib
{
    // Compete with the native layout on sheet count. No rotations or scaling.
    internal static class StripPacking
    {
        internal struct Box { public double X,Y,W,H; public int Group; }
        internal sealed class Layout
        {
            public double[] X,Y,Angle;
            public int[] Sheet,Group;
        }

        // Geometry offsets use rounded joins. A full bounding box safely encloses
        // these parts. Sheets must still fill their box to avoid placing outside stock.
        internal static Box[] Read(int[] counts, double[] xy, int[] qty, bool allowLooseBounds = false)
        {
            var boxes = new List<Box>();
            int k = 0;
            for (int g = 0; g < counts.Length; ++g)
            {
                int n = counts[g];
                if (n < (allowLooseBounds ? 3 : 4)) return null;
                double x = xy[k], y = xy[k+1], r = x, t = y, area = 0;
                for (int i = 0; i < n; ++i)
                {
                    int a = k+2*i, b = k+2*((i+1)%n);
                    x = Math.Min(x,xy[a]); r = Math.Max(r,xy[a]);
                    y = Math.Min(y,xy[a+1]); t = Math.Max(t,xy[a+1]);
                    area += (xy[a]-xy[k])*(xy[b+1]-xy[k+1]) - (xy[b]-xy[k])*(xy[a+1]-xy[k+1]);
                }
                double size = (r-x)*(t-y);
                if (!(size > 0) || double.IsInfinity(size)) return null;
                double fill = Math.Abs(area)/(2*size);
                if (qty == null ? !(Math.Abs(fill-1) <= 1e-12) : !(fill >= (allowLooseBounds ? 0 : .95))) return null;
                for (int j=0; j<(qty == null ? 1 : qty[g]); ++j)
                    boxes.Add(new Box { X=x,Y=y,W=r-x,H=t-y,Group=g });
                k += 2*n;
            }
            return boxes.ToArray();
        }

        // Keep the better complete layout. A tie keeps the column layout.
        internal static Layout Best(Box[] parts, Box[] sheets, double gap, double margin, bool ordered)
        {
            if (parts == null || sheets == null) return null;
            var columns = Try(parts, sheets, gap, margin, sheets.Length, false, ordered);
            int limit = columns == null ? sheets.Length : columns.Sheet.Max();
            return Try(parts, sheets, gap, margin, limit, true, ordered) ?? columns;
        }

        internal static Layout Try(Box[] parts, Box[] sheets, double gap, double margin,
                                   int limit, bool transpose, bool ordered)
        {
            if (parts == null || sheets == null || sheets.Length == 0 || limit < 1 || gap < 0 || margin < 0 ||
                parts.Length == 0 || parts.Length > 1024) return null;
            double Width(Box b) => transpose ? b.H : b.W;
            double Height(Box b) => transpose ? b.W : b.H;
            limit = Math.Min(limit,sheets.Length);
            if (sheets.Any(b => Math.Abs(Width(b)-Width(sheets[0])) > 1e-8 ||
                                Math.Abs(Height(b)-Height(sheets[0])) > 1e-8)) return null;
            double w = sheets.Min(Width)-2*margin+gap;
            double h = sheets.Min(Height)-2*margin+gap;
            int n = parts.Length;
            var indices = Enumerable.Range(0,n);
            if (!ordered) indices = indices.OrderByDescending(i=>Width(parts[i])).ThenByDescending(i=>Height(parts[i]));
            var widths = new List<double>();
            var heights = new List<double>();
            var strip = new int[n];
            var offset = new double[n];
            foreach (int i in indices)
            {
                double u = Width(parts[i])+gap, v = Height(parts[i])+gap;
                if (u > w || v > h) return null;
                int j = ordered ? Math.Max(0,widths.Count-1) : 0;
                while (j < widths.Count && (u > widths[j] || heights[j]+v > h)) ++j;
                if (j == widths.Count) { widths.Add(u); heights.Add(0); }
                strip[i]=j; offset[i]=heights[j]; heights[j]+=v;
            }

            // Backtrack over whole strips so a narrow leftover on one sheet
            // can be traded for useful space on another.
            if (widths.Count > 256) return null;
            var bin = new int[widths.Count];
            var start = new double[widths.Count];
            var used = new double[Math.Min(limit,widths.Count)];
            int budget = 30000;
            bool Assign(int j, int count)
            {
                if (j == widths.Count) return true;
                if (--budget < 0) return false;
                var seen = new HashSet<double>();
                for (int s = ordered && j>0 ? bin[j-1] : 0; s<count; ++s)
                {
                    double old = used[s];
                    if (old+widths[j] > w || !seen.Add(old)) continue;
                    bin[j]=s; start[j]=old; used[s]+=widths[j];
                    if (Assign(j+1,count)) return true;
                    used[s]=old;
                    if (old == 0 || budget <= 0) break;
                }
                return false;
            }
            for (int count=1; count<=used.Length; ++count)
            {
                if (widths.Sum() > count*w || !Assign(0,count)) continue;
                var result = new Layout { X=new double[n],Y=new double[n],Sheet=new int[n],Group=new int[n] };
                for (int i=0; i<n; ++i)
                {
                    result.X[i]=margin+(transpose ? offset[i] : start[strip[i]])-parts[i].X;
                    result.Y[i]=margin+(transpose ? start[strip[i]] : offset[i])-parts[i].Y;
                    result.Sheet[i]=bin[strip[i]];
                    result.Group[i]=parts[i].Group;
                }
                return result;
            }
            return null;
        }
    }
}
