using System;
using System.Collections.Generic;
using System.Linq;
using Box = nest_lib.StripPacking.Box;
using Layout = nest_lib.StripPacking.Layout;

namespace nest_lib
{
    // Complete the earliest sheet before committing to the next one. Only
    // identical, unobstructed sheets are interchangeable. Never change angles.
    internal static class HybridSheetFill
    {
        sealed class Shape
        {
            public double Left,Bottom,Right,Top;
            public readonly List<Box> Cover=new List<Box>();
        }

        // Cover the rotated outline with vertical rectangles. Include both
        // endpoints of each clipped edge, so even sub-bin tabs are covered.
        static Shape Outline(double[] xy,int start,int n,double angle)
        {
            double rad=angle*Math.PI/180, c=Math.Cos(rad), s=Math.Sin(rad);
            var x=new double[n];
            var y=new double[n];
            for (int i=0;i<n;i++)
            {
                double u=xy[start+2*i],v=xy[start+2*i+1];
                x[i]=c*u-s*v;
                y[i]=s*u+c*v;
            }
            var p=new Shape{Left=x.Min(),Right=x.Max(),Bottom=y.Min(),Top=y.Max()};
            const int bins=128;
            double dx=(p.Right-p.Left)/bins, dy=(p.Top-p.Bottom)/bins;
            var low=Enumerable.Repeat(p.Top,bins).ToArray();
            var high=Enumerable.Repeat(p.Bottom,bins).ToArray();
            for (int i=0;i<n;i++)
            {
                int a=i,b=(i+1)%n;
                if (x[a]>x[b]) (a,b)=(b,a);
                if (x[a]==x[b]) continue;
                int first=Math.Max(0,(int)((x[a]-p.Left)/dx)-1);
                int last=Math.Min(bins-1,(int)((x[b]-p.Left)/dx)+1);
                for (int j=first;j<=last;j++)
                {
                    double l=Math.Max(x[a],p.Left+j*dx),r=Math.Min(x[b],p.Left+(j+1)*dx);
                    if (l>=r) continue;
                    double slope=(y[b]-y[a])/(x[b]-x[a]);
                    double u=y[a]+(l-x[a])*slope,v=y[a]+(r-x[a])*slope;
                    low[j]=Math.Min(low[j],Math.Min(u,v));
                    high[j]=Math.Max(high[j],Math.Max(u,v));
                }
            }
            for (int j=0;j<bins;j++)
            {
                if (high[j]<low[j]) { low[j]=p.Bottom; high[j]=p.Top; }
                low[j]=Math.Floor((low[j]-p.Bottom)/dy);
                high[j]=Math.Ceiling((high[j]-p.Bottom)/dy);
            }
            for (int j=0;j<bins;)
            {
                int k=j+1;
                while (k<bins && low[k]==low[j] && high[k]==high[j]) k++;
                p.Cover.Add(new Box{X=p.Left+j*dx,Y=p.Bottom+low[j]*dy,W=(k-j)*dx,H=(high[j]-low[j])*dy});
                j=k;
            }
            return p;
        }

        // At each x, jump above every obstacle that blocks the current y.
        // No lower position can open until one of these contacts clears in x.
        static bool Find(Shape part,List<Box> obstacles,Box stock,double margin,double gap,
            Func<bool> cancelled,out double x,out double y,double reach=0, double left=0)
        {
            x=Math.Max(margin,left)-part.Left;
            y=margin-part.Bottom;
            double limitX=stock.W-margin-part.Right,limitY=stock.H-margin-part.Top;
            // The default returns the first feasible contact. For a rebuild,
            // compare contacts farther right that may sit lower between tabs.
            double bestX=0,bestY=double.PositiveInfinity;

            while (x<=limitX && !cancelled())
            {
                double next=double.PositiveInfinity;
                y=margin-part.Bottom;
                while (y<=limitY)
                {
                    if (cancelled()) return false;
                    double up=y,clear=double.PositiveInfinity;
                    foreach (var b in obstacles)
                    {
                        if (x+part.Right+gap<=b.X || x>=b.X+b.W+gap-part.Left ||
                            y+part.Top+gap<=b.Y || y>=b.Y+b.H+gap-part.Bottom) continue;
                        foreach (var a in part.Cover)
                        {
                            double right=b.X+b.W+gap-a.X, top=b.Y+b.H+gap-a.Y;
                            if (x>=right || x+a.X+a.W+gap<=b.X || y>=top || y+a.Y+a.H+gap<=b.Y) continue;
                            if (top>up) { up=top; clear=right; }
                        }
                    }
                    if (up==y)
                    {
                        if (reach==0) return true;
                        if (double.IsPositiveInfinity(bestY))
                            limitX=Math.Min(limitX,x+reach*(part.Right-part.Left));
                        if (y<bestY)
                        {
                            bestX=x;
                            bestY=y;
                            limitY=y;
                        }
                        if (y==margin-part.Bottom) return true;
                        break;
                    }
                    next=Math.Min(next,clear);
                    y=up;
                }
                x=next;
            }
            x=bestX; y=bestY;
            return !double.IsPositiveInfinity(bestY) && !cancelled();
        }

        internal static void Fill(Layout layout,Box[] stock,int[] starts,int[] counts,double[] xy,
            double[] areas,double margin,double gap,Func<bool> cancelled,Action<string> progress=null)
        {
            var cache=new Dictionary<(int,double),Shape>();
            Shape Get(int i)
            {
                int g=layout.Group[i];
                double angle=layout.Angle?[i]??0;
                if (!cache.TryGetValue((g,angle),out var shape))
                    cache[(g,angle)]=shape=Outline(xy,starts[g],counts[g],angle);
                return shape;
            }
            var sheets=Enumerable.Range(0,layout.X.Length).GroupBy(i=>layout.Sheet[i])
                .OrderBy(g=>g.Key).Select(g=>g.ToList()).ToList();
            double Area(int i)=>areas[layout.Group[i]];
            var blocked=new List<Box>();
            void Reserve(int i,double x,double y)
            {
                foreach (var b in Get(i).Cover)
                    blocked.Add(new Box{X=x+b.X,Y=y+b.Y,W=b.W,H=b.H});
            }
            // Separate strip blocks can have a common top edge after packing.
            // Re-seat exposed pieces across that edge before looking for donors.
            void SettleRows(List<int> current,Box stockSheet)
            {
                double Left(int i)=>layout.X[i]+Get(i).Left;
                double Right(int i)=>layout.X[i]+Get(i).Right;
                double Bottom(int i)=>layout.Y[i]+Get(i).Bottom;
                double Top(int i)=>layout.Y[i]+Get(i).Top;
                double eps=Math.Max(stockSheet.W,stockSheet.H)*2e-8;
                var rows=current.Where(i=>Bottom(i)>margin+eps)
                    .GroupBy(i=>Math.Round(Bottom(i)/eps))
                    .ToArray();
                foreach (var row in rows)
                {
                    if (cancelled()) return;
                    var pieces=row.OrderBy(Left).ToArray();
                    // A lone exposed part may need to slide sideways before its
                    // tabs can drop. Keep its search within the existing footprint.
                    if (pieces.Length==1)
                    {
                        int i=pieces[0];
                        var shape=Get(i);
                        double width=shape.Right-shape.Left;
                        if (current.Any(j=>j!=i && Top(j)+gap>Bottom(i)+eps &&
                            Left(i)<Right(j)-eps && Right(i)>Left(j)+eps)) continue;
                        blocked.Clear();
                        foreach (int j in current) if (j!=i) Reserve(j,layout.X[j],layout.Y[j]);
                        var window=stockSheet;
                        window.W=Math.Min(window.W,current.Max(Right)+margin);
                        if (Find(shape,blocked,window,margin,gap+eps,cancelled,out double x,out double y,
                            .5,Left(i)-.25*width) && y<layout.Y[i]-eps)
                        {
                            layout.X[i]=x;
                            layout.Y[i]=y;
                        }
                        continue;
                    }
                    var others=current.Except(pieces).ToArray();
                    // Leave existing interlocks and anything supporting another
                    // row alone. Only move a row sitting on rectangular bounds.
                    double floor=pieces.Min(Bottom);
                    if (others.Any(j=>Top(j)+gap>floor+eps &&
                        pieces.Any(i=>Left(i)<Right(j)-eps && Right(i)>Left(j)+eps))) continue;
                    double oldLeft=pieces.Min(Left),oldRight=pieces.Max(Right),oldTop=pieces.Max(Top);
                    double bestCost=(oldRight-oldLeft)*(oldTop-floor);
                    var xs=new double[pieces.Length];
                    var ys=new double[pieces.Length];
                    foreach (var reach in new[]{0d,.12,.3})
                    {
                        blocked.Clear();
                        foreach (int j in others) Reserve(j,layout.X[j],layout.Y[j]);
                        double end=0,top=0;
                        bool fits=true;
                        for (int k=0;k<pieces.Length;k++)
                        {
                            int i=pieces[k];
                            var shape=Get(i);
                            if (!Find(shape,blocked,stockSheet,margin,gap+eps,cancelled,out xs[k],out ys[k],reach))
                            {
                                fits=false;
                                break;
                            }
                            end=Math.Max(end,xs[k]+shape.Right);
                            top=Math.Max(top,ys[k]+shape.Top);
                            Reserve(i,xs[k],ys[k]);
                        }
                        if (!fits || end>oldRight+2*eps || top>oldTop+2*eps) continue;
                        double cost=Math.Max(0,end-oldLeft)*Math.Max(0,top-floor);
                        if (cost>=bestCost-eps) continue;
                        bestCost=cost;
                        for (int k=0;k<pieces.Length;k++)
                        {
                            layout.X[pieces[k]]=xs[k];
                            layout.Y[pieces[k]]=ys[k];
                        }
                    }
                }
            }
            int initialCount=sheets.Count;
            for (int target=0;sheets.Count>0;target++)
            {
                if (cancelled()) return;
                progress?.Invoke($"Fill {target+1}/{initialCount}");
                sheets=sheets.OrderByDescending(members=>members.Sum(Area)).ToList();
                var current=sheets[0];
                sheets.RemoveAt(0);
                if (sheets.Count>0) SettleRows(current,stock[target]);
                blocked.Clear();
                foreach (int i in current)
                {
                    layout.Sheet[i]=target;
                    if (sheets.Count>0) Reserve(i,layout.X[i],layout.Y[i]);
                }
                // A failed orientation cannot become feasible as we add parts.
                var failed=new HashSet<Shape>();
                foreach (var donor in sheets.AsEnumerable().Reverse())
                {
                    foreach (int i in donor.OrderByDescending(Area).ThenByDescending(i=>layout.Y[i]).ToArray())
                    {
                        if (cancelled()) return;
                        var shape=Get(i);
                        if (failed.Contains(shape)) continue;
                        if (!Find(shape,blocked,stock[target],margin,gap,cancelled,out double x,out double y))
                        {
                            failed.Add(shape);
                            continue;
                        }
                        donor.Remove(i);
                        layout.Sheet[i]=target;
                        layout.X[i]=x;
                        layout.Y[i]=y;
                        Reserve(i,layout.X[i],layout.Y[i]);
                    }
                }
                sheets.RemoveAll(members=>members.Count==0);
            }
            // Filling a later sheet can push its load above a completed one.
            // Renumber interchangeable stock by the actual final utilization.
            var ranked=Enumerable.Range(0,layout.X.Length).GroupBy(i=>layout.Sheet[i])
                .OrderByDescending(members=>members.Sum(Area)).ToArray();
            for (int rank=0;rank<ranked.Length;rank++)
            {
                foreach (int i in ranked[rank]) layout.Sheet[i]=rank;
            }

            // Moving pieces to earlier sheets can leave gaps inside the last
            // stack. Rebuild that sheet from scratch in several orders. Keep
            // the original unless every piece fits and the offcut improves.
            if (ranked.Length<2) return;
            int last=ranked.Length-1;
            var ids=ranked[last].ToArray();
            var sheet=stock[last];
            double Width(int i)=>Get(i).Right-Get(i).Left;
            double Height(int i)=>Get(i).Top-Get(i).Bottom;
            double Used(double right,double top)=>Math.Min(right/sheet.W,top/sheet.H);
            double lastRight=ids.Max(i=>layout.X[i]+Get(i).Right);
            double lastTop=ids.Max(i=>layout.Y[i]+Get(i).Top);
            double bestUsed=Used(lastRight,lastTop),bestArea=lastRight*lastTop;
            // Keep contacts clear of roundoff when coordinates are exported.
            double trialGap=gap+Math.Max(sheet.W,sheet.H)*2e-8;
            var trialX=new double[layout.X.Length];
            var trialY=new double[layout.Y.Length];
            var orders=new[]{
                ids.OrderByDescending(Width).ThenByDescending(Height).ToArray(),
                ids.OrderByDescending(Height).ThenByDescending(Width).ToArray(),
                ids.OrderByDescending(Area).ToArray(),
                ids.OrderBy(i=>layout.X[i]+Get(i).Left).ThenBy(i=>layout.Y[i]+Get(i).Bottom).ToArray()
            };
            // Allow a lateral shift of a fraction of the part width to
            // find a lower contact. Limit retries on large last sheets.
            var reaches=ids.Length>100 ? new[]{.1} : new[]{0d,.05,.1,.2,.4};
            // With a small tail, try changing the neighbors of each part.
            // A narrow exposed tab can prevent an entire column from settling.
            IEnumerable<int[]> Trials()
            {
                foreach (var order in orders) yield return order;
                if (ids.Length>14) yield break;
                // Repeat the original orders with the narrower offcut constraint.
                foreach (var order in orders) yield return order;
                var byRow=ids.OrderBy(i=>layout.Y[i]+Get(i).Bottom)
                    .ThenBy(i=>layout.X[i]+Get(i).Left).ToArray();
                yield return byRow;
                // For a small remainder, anchor the widest piece and vary
                // the order above it. A fixed seed keeps reruns repeatable.
                if (ids.Length>=5 && ids.Length<=10)
                {
                    var rng=new Random(11);
                    var sorted=ids.OrderByDescending(Width).ThenByDescending(Height).ToArray();
                    for (int k=0;k<384;k++)
                    {
                        var trial=(int[])sorted.Clone();
                        for (int i=trial.Length-1;i>1;i--)
                        {
                            int j=rng.Next(1,i+1);
                            (trial[i],trial[j])=(trial[j],trial[i]);
                        }
                        yield return trial;
                    }
                }
                for (int i=0;i<ids.Length;i++)
                for (int j=i+1;j<ids.Length;j++)
                {
                    if (Get(byRow[i])==Get(byRow[j])) continue;
                    var trial=(int[])byRow.Clone();
                    (trial[i],trial[j])=(trial[j],trial[i]);
                    yield return trial;
                }
            }
            var trials=Trials().ToArray();
            double minWidth=ids.Max(Width)+margin;
            int attempt=0;
            foreach (var order in trials)
            foreach (double reach in reaches)
            {
                if (cancelled()) return;
                blocked.Clear();
                attempt++;
                progress?.Invoke($"Last sheet {attempt}/{trials.Length*reaches.Length}");
                var window=sheet;
                // A lateral search must not discard a lower contact just
                // because its first choice would waste the existing offcut.
                if (reach>0 && attempt>orders.Length*reaches.Length && bestUsed*sheet.W>=minWidth-1e-8)
                    window.W=Math.Min(sheet.W,bestUsed*sheet.W+margin+1e-8);
                double right=0,top=0;
                bool complete=true;
                foreach (int i in order)
                {
                    var shape=Get(i);
                    if (!Find(shape,blocked,window,margin,trialGap,cancelled,out trialX[i],out trialY[i],reach))
                    {
                        complete=false;
                        break;
                    }
                    right=Math.Max(right,trialX[i]+shape.Right);
                    top=Math.Max(top,trialY[i]+shape.Top);
                    if (Used(right,top)>bestUsed+1e-9)
                    {
                        complete=false;
                        break;
                    }
                    Reserve(i,trialX[i],trialY[i]);
                }

                double used=Used(right,top);
                if (!complete || (used>=bestUsed-1e-9 && right*top>=bestArea-1e-8)) continue;
                foreach (int i in ids)
                {
                    layout.X[i]=trialX[i];
                    layout.Y[i]=trialY[i];
                }
                bestUsed=used;
                bestArea=right*top;
            }
        }
    }
}
