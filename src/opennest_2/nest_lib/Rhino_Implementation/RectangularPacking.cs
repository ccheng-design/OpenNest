using System;
using System.Collections.Generic;
using System.Linq;
using Box = nest_lib.StripPacking.Box;
using Layout = nest_lib.StripPacking.Layout;

namespace nest_lib
{
    // Work in sheet-local coordinates. The gap rides on the top and right of
    // each box, with one gap added back at the outer edge of the sheet.
    internal static class RectangularPacking
    {
        internal enum Method { Box = 0, Gravity = 1, BottomLeft = 3, MinimumWaste = 6, Jostle = 8, Guillotine = 9, Shelf = 10 }

        private sealed class Region
        {
            public double X, Y, W, H;
            public double Right => X + W;
            public double Top => Y + H;
            public int Index;
            public bool Turn, Shelf;

            public Region(double x, double y, double w, double h)
            {
                X = x; Y = y; W = w; H = h;
            }
        }

        private sealed class Bin
        {
            readonly double width, height;
            readonly List<Region> free = new List<Region>();
            internal readonly List<Region> Items = new List<Region>();

            internal Bin(double w, double h)
            {
                width = w; height = h;
                Reset();
            }

            void Reset()
            {
                free.Clear();
                Add(0, 0, width, height);
            }

            void Add(double x, double y, double w, double h, bool shelf = false)
            {
                if (w > 0 && h > 0) free.Add(new Region(x,y,w,h) { Shelf = shelf });
            }

            internal bool Place(int index, double w, double h, bool rotate, Method method, int variant)
            {
                double usedRight=0, usedTop=0;
                if ((int)method < 7)
                    foreach (var entry in Items)
                    {
                        usedRight=Math.Max(usedRight,entry.Right);
                        usedTop=Math.Max(usedTop,entry.Top);
                    }
                Region fit = null, item = null;
                double best = double.PositiveInfinity, tie = double.PositiveInfinity;
                foreach (var r in free)
                {
                    for (int turn = 0; turn <= (rotate && w != h ? 1 : 0); turn++)
                    {
                        double a = turn == 0 ? w : h, b = turn == 0 ? h : w;
                        if (a > r.W || b > r.H) continue;
                        double dx = r.W-a, dy = r.H-b;
                        double cost, secondary;
                        if ((int)method < 7)
                        {
                            double right = Math.Max(usedRight,r.X+a), top = Math.Max(usedTop,r.Y+b);
                            cost = method == Method.Box ? right*top :
                                   method == Method.Gravity ? 2*right+top :
                                   method == Method.BottomLeft ? r.Y :
                                   Math.Min(right/width,top/height);
                            secondary = method == Method.BottomLeft ? r.X : r.W*r.H-a*b;
                        }
                        else if (method == Method.Shelf)
                        {
                            // Fill an existing shelf before opening a new row.
                            cost = r.Shelf ? dy : height + b;
                            secondary = dx;
                        }
                        else if (method == Method.Jostle)
                        {
                            cost = variant % 2 == 0 ? r.Y+b : r.X+a;
                            secondary = variant % 2 == 0 ? r.X : r.Y;
                        }
                        else
                        {
                            cost = r.W*r.H-a*b;
                            secondary = Math.Min(dx,dy);
                        }
                        if (cost > best || (cost == best && secondary >= tie)) continue;
                        best = cost; tie = secondary; fit = r;
                        item = new Region(r.X,r.Y,a,b) { Index = index, Turn = turn == 1 };
                    }
                }
                if (fit == null) return false;
                Items.Add(item);
                if (method == Method.Jostle || (int)method < 7) Subtract(item);
                else
                {
                    free.Remove(fit);
                    double dx = fit.W-item.W, dy = fit.H-item.H;
                    if (method == Method.Shelf)
                    {
                        Add(item.Right,fit.Y,dx,fit.Shelf ? fit.H : item.H,true);
                        if (!fit.Shelf) Add(fit.X,item.Top,fit.W,dy);
                    }
                    else
                    {
                        // A full horizontal or vertical cut, then one crosscut.
                        // Never merge offcuts across an earlier cut.
                        bool horizontal = variant % 3 == 0 ? dx*item.H <= dy*item.W : variant % 3 == 1;
                        Add(item.Right,fit.Y,dx,horizontal ? item.H : fit.H);
                        Add(fit.X,item.Top,horizontal ? fit.W : item.W,dy);
                    }
                }
                return true;
            }

            // Maximal empty rectangles may overlap each other but never a part.
            void Subtract(Region p)
            {
                for (int i=free.Count-1; i>=0; --i)
                {
                    var r = free[i];
                    if (p.X >= r.Right || p.Right <= r.X || p.Y >= r.Top || p.Top <= r.Y) continue;
                    free.RemoveAt(i);
                    Add(r.X,r.Y,p.X-r.X,r.H);
                    Add(p.Right,r.Y,r.Right-p.Right,r.H);
                    Add(r.X,r.Y,r.W,p.Y-r.Y);
                    Add(r.X,p.Top,r.W,r.Top-p.Top);
                }
                for (int i=free.Count-1; i>=0; --i)
                {
                    var a = free[i];
                    for (int j=0; j<free.Count; ++j)
                    {
                        var b = free[j];
                        if (i != j && a.X >= b.X && a.Y >= b.Y && a.Right <= b.Right && a.Top <= b.Top)
                        { free.RemoveAt(i); break; }
                    }
                }
            }

            // Sweep from the leading edge so each part stops at its nearest
            // blocker. Reversing the sweep can free a pocket on the other side.
            void Slide(bool vertical, bool reverse)
            {
                double Key(Region p) => vertical ? p.Y : p.X;
                var order = reverse ? Items.OrderByDescending(Key) : Items.OrderBy(Key);
                foreach (var p in order)
                {
                    double target = reverse ? (vertical ? height-p.H : width-p.W) : 0;
                    foreach (var q in Items)
                    {
                        if (p == q) continue;
                        double overlap = vertical ? Math.Min(p.Right,q.Right)-Math.Max(p.X,q.X)
                                                  : Math.Min(p.Top,q.Top)-Math.Max(p.Y,q.Y);
                        // Subtraction on a reverse sweep may move a touching edge by an ulp.
                        if (overlap <= 1e-12 * Math.Max(width,height)) continue;
                        if (reverse && Key(q) > Key(p))
                            target = Math.Min(target,Key(q)-(vertical ? p.H : p.W));
                        if (!reverse && Key(q) < Key(p))
                            target = Math.Max(target,vertical ? q.Top : q.Right);
                    }
                    if (vertical) p.Y = target; else p.X = target;
                }
            }

            internal void Shake(int direction, bool rebuild = true)
            {
                Slide(false,(direction & 1) != 0);
                Slide(true,(direction & 2) != 0);
                if (!rebuild) return;
                Reset();
                foreach (var p in Items) Subtract(p);
            }

            // Reject a numerically invalid sweep before publishing a layout.
            internal bool Valid()
            {
                double tol = Math.Max(width,height)*1e-11;
                for (int i=0; i<Items.Count; ++i)
                {
                    var a=Items[i];
                    if (a.X < -tol || a.Y < -tol || a.Right > width+tol || a.Top > height+tol) return false;
                    for (int j=0; j<i; ++j)
                    {
                        var b=Items[j];
                        if (a.Right>b.X+tol && b.Right>a.X+tol && a.Top>b.Y+tol && b.Top>a.Y+tol)
                            return false;
                    }
                }
                return true;
            }

            internal void Tighten()
            {
                Slide(true,false);
                Slide(false,false);
                Slide(true,false);
            }
        }

        internal static string Incompatible(int engine, int placement, int tightening)
        {
            if (engine < 0 || engine > 3 || placement < 0 || placement > 11 || tightening < 0 || tightening > 4)
                return "Invalid engine, placement or tightening selection.";
            if (placement == 11 && engine != 0)
                return "Choose Auto for Hybrid Strip Packing. It combines rectangular strips with polygon nesting.";
            if (engine == 1 && placement > 6)
                return "NFP uses Box through Minimum Waste. Choose Auto for Strip Packing, Jostle, Guillotine or Shelf.";
            if (engine == 2 && placement != 0 && placement != 1 && placement != 3 && placement != 6)
                return "MaxRects supports Box, Gravity, Bottom Left and Minimum Waste.";
            if (engine == 3 && placement < 7)
                return "Bounding Box supports Strip Packing, Jostle, Guillotine and Shelf.";
            if (tightening == 3 && (engine > 1 || placement > 2))
                return "NFP Compaction requires Auto or NFP with Box, Gravity or Squeeze.";
            return null;
        }

        // Keep the native rectangular shortcut from replacing an explicit NFP
        // request. Subdividing an edge changes neither the outline nor its origin.
        internal static void RequirePolygonPath(List<int> counts, List<double> xy)
        {
            if (counts.Count == 0 || (counts[0] != 4 && counts[0] != 5)) return;
            double dx = (xy[2]-xy[0])/3, dy = (xy[3]-xy[1])/3;
            xy.InsertRange(2,new[]{xy[0]+dx,xy[1]+dy,xy[0]+2*dx,xy[1]+2*dy});
            counts[0] += 2;
        }

        // All post-processing is translation only. Work with the actual rotated
        // outline bounds, preserving the native part IDs, angles and sheet IDs.
        internal static void Compact(int mode, Box[] sheets, int[] counts, double[] xy,
            Layout layout, double gap, double margin, Func<bool> cancelled)
        {
            if (mode == 0 || mode == 3) return;
            var first = new int[counts.Length];
            for (int g=1; g<counts.Length; g++) first[g]=first[g-1]+2*counts[g-1];
            foreach (var sheet in Enumerable.Range(0,layout.Sheet.Length)
                .Where(i=>layout.Sheet[i]>=0 && layout.Sheet[i]<sheets.Length).GroupBy(i=>layout.Sheet[i]))
            {
                var stock=sheets[sheet.Key];
                double w=stock.W-2*margin+gap, h=stock.H-2*margin+gap;
                var original=new Bin(w,h);
                var members=new Dictionary<int,List<int>>();
                foreach (int i in sheet)
                {
                    int g=layout.Group[i];
                    if (g<0 || g>=counts.Length || counts[g]<3) return;
                    double theta=(layout.Angle?[i] ?? 0)*Math.PI/180;
                    double c=Math.Cos(theta), s=Math.Sin(theta);
                    double l=double.MaxValue,b=l,r=double.MinValue,t=r;
                    for (int k=first[g]; k<first[g]+2*counts[g]; k+=2)
                    {
                        double x=c*xy[k]-s*xy[k+1], y=s*xy[k]+c*xy[k+1];
                        l=Math.Min(l,x); r=Math.Max(r,x); b=Math.Min(b,y); t=Math.Max(t,y);
                    }
                    var p=new Region(l+layout.X[i]-margin,b+layout.Y[i]-margin,r-l+gap,t-b+gap) { Index=i };
                    members[i]=new List<int>{i};
                    // Interlocked outlines and parts in holes move as a rigid unit.
                    for (int j=original.Items.Count-1; j>=0; --j)
                    {
                        var q=original.Items[j];
                        if (p.Right<=q.X+1e-10 || q.Right<=p.X+1e-10 ||
                            p.Top<=q.Y+1e-10 || q.Top<=p.Y+1e-10) continue;
                        double x=Math.Min(p.X,q.X), y=Math.Min(p.Y,q.Y);
                        p=new Region(x,y,Math.Max(p.Right,q.Right)-x,Math.Max(p.Top,q.Top)-y){Index=i};
                        members[i].AddRange(members[q.Index]);
                        original.Items.RemoveAt(j);
                        j=original.Items.Count;
                    }
                    original.Items.Add(p);
                }
                if (!original.Valid()) continue;
                double Score(Bin bin) => bin.Items.Max(p=>p.Right)*bin.Items.Max(p=>p.Top);
                var best=original;
                double score=Score(original);
                // Directional tries bottom/left. Jostle starts from opposing
                // corners. Automatic tests both sets against the unmodified sheet.
                for (int d=mode==1 ? 1 : 0; d<=(mode==2 ? 0 : 3); ++d)
                {
                    if (cancelled()) return;
                    var trial=new Bin(w,h);
                    foreach (var p in original.Items)
                        trial.Items.Add(new Region(p.X,p.Y,p.W,p.H){Index=p.Index});
                    if (d!=0) trial.Shake(d,false);
                    trial.Tighten();
                    double candidate=Score(trial);
                    if (candidate < score && trial.Valid()) { best=trial; score=candidate; }
                }
                for (int j=0; j<original.Items.Count; ++j)
                {
                    var p=original.Items[j]; var q=best.Items[j];
                    foreach (int i in members[p.Index])
                    {
                        layout.X[i]+=q.X-p.X;
                        layout.Y[i]+=q.Y-p.Y;
                    }
                }
            }
        }

        internal static Layout Solve(Method method, Box[] parts, Box[] stock, double gap,
            double margin, bool[] canTurn, bool ordered, Func<bool> cancelled)
        {
            if (parts.Length == 0 || stock.Length == 0 || gap < 0 || margin < 0) return null;
            Layout best = null;
            int fewest = stock.Length+1;
            double smallest = double.PositiveInfinity;
            int variants = method == Method.Guillotine ? 3 : method == Method.Jostle ? 2 : 1;
            int orders = ordered ? 1 : method == Method.Guillotine ? 5 : 3;
            // Allowing rotation should never lose the best fixed-orientation layout.
            int passes = orders * variants;
            int total = canTurn.Any(v=>v) ? 2*passes : passes;
            for (int pass=0; pass<total; ++pass)
            {
                var bins = new List<Bin>();
                int sort = (pass % passes) / variants;
                IEnumerable<int> sequence = Enumerable.Range(0,parts.Length);
                if (!ordered)
                {
                    sequence = sequence.OrderByDescending(i => sort == 0 || sort == 3 ? parts[i].H :
                        sort == 2 ? parts[i].W*parts[i].H : parts[i].W).ThenByDescending(i=>parts[i].W);
                    if (sort >= 3)
                    {
                        // Mix repeated sizes in proportion to the estimated sheet count.
                        // This keeps small parts available to fill narrow offcuts.
                        double capacity=(stock[0].W-2*margin+gap)*(stock[0].H-2*margin+gap);
                        if (capacity <= 0) return null;
                        double demand=parts.Sum(p=>(p.W+gap)*(p.H+gap));
                        int batches=(int)Math.Max(1,Math.Min(stock.Length,Math.Ceiling(demand/capacity)));
                        sequence = sequence.GroupBy(i=>(parts[i].W,parts[i].H))
                            .SelectMany(group => {
                                int size=(group.Count()+batches-1)/batches;
                                return group.Select((index,k)=>(index,batch:k/size));
                            }).OrderBy(entry=>entry.batch).Select(entry=>entry.index);
                    }
                }
                bool complete = true;
                foreach (int i in sequence)
                {
                    if (cancelled()) return null;
                    var p = parts[i];
                    bool placed = false;
                    for (int s=ordered ? Math.Max(0,bins.Count-1) : 0; s<Math.Min(stock.Length,fewest); ++s)
                    {
                        if (s == bins.Count)
                            bins.Add(new Bin(stock[s].W-2*margin+gap,stock[s].H-2*margin+gap));
                        var bin = bins[s];
                        placed = bin.Place(i,p.W+gap,p.H+gap,pass < passes && canTurn[i],method,pass);
                        if (!placed && method == Method.Jostle && bin.Items.Count > 0)
                        {
                            // Skip full bins and impossible dimensions before rebuilding free space.
                            double w=stock[s].W-2*margin+gap, h=stock[s].H-2*margin+gap;
                            if (w*h-bin.Items.Sum(q=>q.W*q.H) >= (p.W+gap)*(p.H+gap) &&
                                ((p.W+gap<=w && p.H+gap<=h) || (pass < passes && canTurn[i] && p.H+gap<=w && p.W+gap<=h)))
                            {
                                foreach (int direction in new[]{3,1,2,0})
                                {
                                    if (cancelled()) return null;
                                    bin.Shake(direction);
                                    if (bin.Place(i,p.W+gap,p.H+gap,pass < passes && canTurn[i],method,pass))
                                    { placed = true; break; }
                                }
                            }
                        }
                        if (placed) break;
                    }
                    if (!placed) { complete=false; break; }
                }
                if (!complete) continue;
                if (method == Method.Jostle)
                {
                    foreach (var bin in bins) bin.Tighten();
                    if (bins.Any(bin=>!bin.Valid())) continue;
                }
                double area = bins.Where(b=>b.Items.Count>0).Sum(b=>b.Items.Max(p=>p.Right)*b.Items.Max(p=>p.Top));
                if (bins.Count == fewest && area >= smallest) continue;
                int n = parts.Length;
                best = new Layout { X=new double[n], Y=new double[n], Angle=new double[n],
                                    Sheet=new int[n], Group=new int[n] };
                fewest=bins.Count; smallest=area;
                for (int s=0; s<bins.Count; ++s)
                    foreach (var r in bins[s].Items)
                    {
                        int i=r.Index;
                        var p=parts[i];
                        // A positive quarter turn maps (x,y) to (-y,x).
                        best.X[i]=margin+r.X-(r.Turn ? -p.Y-p.H : p.X);
                        best.Y[i]=margin+r.Y-(r.Turn ? p.X : p.Y);
                        best.Angle[i]=r.Turn ? 90 : 0;
                        best.Sheet[i]=s; best.Group[i]=p.Group;
                    }
            }
            return best;
        }
    }
}
