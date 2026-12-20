using System;
using System.Collections.Generic;
using System.Linq;

namespace nest_lib
{
    // Each strip pass works on pre-oriented outlines in sheet-local coordinates.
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

        internal static int[] ResolveRotations(int[] overrides,int global)
            => overrides.Select(n=>n>0?n:Math.Max(1,global)).ToArray();

        // Rotate about the same origin used by applyDllLayout. Recompute the
        // actual bounds, since rotating a bounding box overstates tilted parts.
        internal static IEnumerable<(double[] points,double[] angles)> Orientations(
            int[] counts,double[] xy,int[] rotations,Box stock,double margin,bool all,Func<bool> cancelled)
        {
            var zero=new double[counts.Length];
            yield return (xy,zero);
            if (rotations.All(n=>n<=2)) yield break;
            var fit=new double[counts.Length];
            var wide=new double[counts.Length];
            var tall=new double[counts.Length];
            var candidates=new List<double[]>();
            int start=0;
            for (int g=0;g<counts.Length;g++)
            {
                int n=rotations[g];
                // Opposite orientations have identical envelope dimensions.
                int unique=n%2==0?n/2:n;
                int samples=Math.Min(8,unique);
                double bestArea=double.PositiveInfinity, minW=bestArea, minH=bestArea;
                for (int k=0;k<samples;k++)
                {
                    if (cancelled()) yield break;
                    int index=(int)Math.Round((double)k*unique/samples);
                    double angle=360.0*index/n;
                    if (k>0 && all)
                    {
                        if (candidates.Count<k) candidates.Add(new double[counts.Length]);
                        candidates[k-1][g]=angle;
                    }
                    var (c,s)=Basis(angle);
                    double l=double.MaxValue,b=l,r=-l,t=-l;
                    for (int i=start;i<start+2*counts[g];i+=2)
                    {
                        double x=c*xy[i]-s*xy[i+1], y=s*xy[i]+c*xy[i+1];
                        l=Math.Min(l,x); r=Math.Max(r,x);
                        b=Math.Min(b,y); t=Math.Max(t,y);
                    }
                    double w=r-l,h=t-b;
                    if (w>stock.W-2*margin || h>stock.H-2*margin) continue;
                    if (w*h<bestArea) { bestArea=w*h; fit[g]=angle; }
                    if (w<minW) { minW=w; tall[g]=angle; }
                    if (h<minH) { minH=h; wide[g]=angle; }
                }
                start+=2*counts[g];
            }
            candidates.Insert(0,fit);
            candidates.Add(wide);
            candidates.Add(tall);
            var seen=new List<double[]> { zero };
            foreach (var angles in candidates)
            {
                if (cancelled()) yield break;
                if (seen.Any(a=>a.SequenceEqual(angles))) continue;
                seen.Add(angles);
                var points=new double[xy.Length];
                int i=0;
                for (int g=0;g<counts.Length;g++)
                {
                    var (c,s)=Basis(angles[g]);
                    for (int end=i+2*counts[g];i<end;i+=2)
                    {
                        points[i]=c*xy[i]-s*xy[i+1];
                        points[i+1]=s*xy[i]+c*xy[i+1];
                    }
                }
                yield return (points,angles);
            }
        }

        static (double c,double s) Basis(double angle)
        {
            if (angle==90) return (0,1);
            double a=angle*Math.PI/180;
            return (Math.Cos(a),Math.Sin(a));
        }

        internal static Layout SolveOriented(int method,int[] counts,double[] xy,int[] qty,
            int[] rotations,Box[] stock,double gap,double margin,bool ordered,bool all,Func<bool> cancelled)
        {
            return SolveOriented(method,counts,xy,qty,rotations,stock,gap,margin,ordered,all,cancelled,out _);
        }

        internal static Layout SolveOriented(int method,int[] counts,double[] xy,int[] qty,
            int[] rotations,Box[] stock,double gap,double margin,bool ordered,bool all,Func<bool> cancelled,
            out Box[] selected)
        {
            Layout best=null;
            Box[] winning=null;
            double area=double.PositiveInfinity;
            selected=null;
            foreach (var (points,angles) in Orientations(counts,xy,rotations,stock[0],margin,all,cancelled))
            {
                var parts=Read(counts,points,qty,true);
                if (parts==null || cancelled()) return null;
                var turns=parts.Select(p=>rotations[p.Group]%4==0).ToArray();
                if (method!=7)
                {
                    Evaluate(RectangularPacking.Solve((RectangularPacking.Method)method,parts,stock,
                        gap,margin,turns,ordered,cancelled),parts,angles);
                    continue;
                }
                Evaluate(Best(parts,stock,gap,margin,ordered),parts,angles);
                // Mix orientations within one strip job, including separate
                // copies of a single group. Keep the original pass on ties.
                if (parts.Length<2 || !turns.Any(t=>t) || angles.Any(a=>a!=0)) continue;
                for (int pass=0;pass<(all?4:2) && !cancelled();pass++)
                {
                    var mixed=(Box[])parts.Clone();
                    var degrees=new double[parts.Length];
                    for (int i=0;i<parts.Length;i++)
                    {
                        var p=parts[i];
                        if (!turns[i] || p.W==p.H) continue;
                        bool rotate=pass<2 ? (i%2==pass) : (p.Group%2==pass-2);
                        if (!rotate) continue;
                        mixed[i]=new Box{X=-p.Y-p.H,Y=p.X,W=p.H,H=p.W,Group=p.Group};
                        degrees[i]=90;
                    }
                    if (!degrees.Any(d=>d!=0)) continue;
                    var result=Best(mixed,stock,gap,margin,ordered);
                    if (result!=null) result.Angle=degrees;
                    Evaluate(result,mixed,angles);
                }
            }
            selected=winning;
            return best;

            void Evaluate(Layout layout,Box[] parts,double[] angles)
            {
                if (layout==null) return;
                if (layout.Angle==null) layout.Angle=new double[parts.Length];
                double right=0,top=0;
                int last=layout.Sheet.Max();
                for (int i=0;i<parts.Length;i++)
                {
                    var p=parts[i];
                    if (layout.Sheet[i]==last)
                    {
                        bool turn=method!=7 && layout.Angle[i]==90;
                        right=Math.Max(right,layout.X[i]+(turn?-p.Y:p.X+p.W));
                        top=Math.Max(top,layout.Y[i]+(turn?p.X+p.W:p.Y+p.H));
                    }
                    layout.Angle[i]=(layout.Angle[i]+angles[p.Group])%360;
                }
                if (best==null || last<best.Sheet.Max() || (last==best.Sheet.Max() && right*top<area-1e-8))
                {
                    best=layout;
                    winning=parts;
                    area=right*top;
                }
            }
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
