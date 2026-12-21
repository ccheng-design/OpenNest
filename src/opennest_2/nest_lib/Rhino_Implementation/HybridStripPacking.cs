using System;
using System.Collections.Generic;
using System.Linq;
using NfpNest;
using Box = nest_lib.StripPacking.Box;
using Layout = nest_lib.StripPacking.Layout;

namespace nest_lib
{
    // Coordinates are local to the sheet, just like the C API. Group numbers
    // always refer to the original input, even during a reduced NFP solve.
    internal sealed class HybridStripPacking
    {
        internal int[] Counts, Qty, Rotations, Holes, HoleSizes;
        internal double[] XY, HoleXY;
        internal int[] Sheets, Voids, VoidSizes;
        internal double[] StockXY, VoidXY;
        internal bool Ordered;
        internal string Strategy { get; private set; }
        // The worker owns the layout. Publish immutable labels so the timer
        // never enumerates a candidate while it is being rebuilt.
        internal volatile string Progress = "Preparing strips";
        internal volatile bool NativeRunning;
        int passes;
        double sheetArea;
        string score = "";
        void Pass(string phase) => Progress = $"Pass {++passes} | {phase}{score}";

        Layout best;
        int used;
        double lastArea;
        internal double[] NetAreas;
        double[] areas, loads;

        void Consider(Layout candidate, string strategy, double area=double.PositiveInfinity)
        {
            if (candidate == null || candidate.X.Length != Qty.Sum()) return;
            int sheets = candidate.Sheet.Distinct().Count();
            if (sheets>used) return;
            var fill=candidate.Sheet.Select((s,i)=>(s,i)).GroupBy(p=>p.s)
                .Select(g=>g.Sum(p=>areas[candidate.Group[p.i]])).OrderByDescending(v=>v).ToArray();
            if (sheets==used)
            {
                int comparison=0;
                if (!Ordered && sheets>1)
                    for (int i=0;i<sheets;i++)
                    {
                        if (Math.Abs(fill[i]-loads[i])<=1e-9*Math.Max(1,loads[i])) continue;
                        comparison=fill[i].CompareTo(loads[i]);
                        break;
                    }
                if (comparison<0 || (comparison==0 && area>=lastArea)) return;
            }
            loads=fill;
            lastArea=area;
            best = candidate;
            used = sheets;
            Strategy = strategy;
            score = $" | {sheets} " + (sheets==1 ? "sheet" : "sheets");
            if (sheetArea>0 && NetAreas!=null && NetAreas.All(v=>v>0 && !double.IsInfinity(v)))
                score += $" | {100*loads.Sum()/(sheets*sheetArea):F1}%";
            Progress = $"Pass {passes} | {strategy}{score}";
        }

        // Enclose every edge over each bin, including vertical edges. Sampling
        // only the bin centers could miss a narrow tab. Expand by half the gap
        // on each side so the two facing contours share the clearance.
        (double shift,double pitch,bool share) Pattern(Box[] row, int[] starts, double[] points, bool swap,
            double width, double height, double gap, double available,bool mixed=false)
        {
            const int bins=2048;
            double step=(width+gap)/bins;
            double[] top=new double[bins], bottom=Enumerable.Repeat(height,bins).ToArray();
            foreach (var b in row.GroupBy(p=>p.Group).Select(g=>g.First()))
            {
                int n=Counts[b.Group], start=starts[b.Group];
                double center=mixed?(width-(swap?b.H:b.W))*.5:0;
                double lift=mixed?height-(swap?b.W:b.H):0;
                for (int i=0;i<n;i++)
                {
                    int a=start+2*i, c=start+2*((i+1)%n);
                    double x=points[a]-b.X, y=points[a+1]-b.Y, u=points[c]-b.X, v=points[c+1]-b.Y;
                    if (swap) { (x,y)=(y,x); (u,v)=(v,u); }
                    x+=center; u+=center;
                    if (x>u) { (x,u)=(u,x); (y,v)=(v,y); }
                    int first=Math.Max(0,(int)Math.Floor(x/step)-1);
                    int last=Math.Min(bins-1,(int)Math.Floor((u+gap)/step)+1);
                    for (int j=first;j<=last;j++)
                    {
                        double lo=y, hi=v;
                        if (u>x)
                        {
                            double left=Math.Min(u,Math.Max(x,j*step-gap));
                            double right=Math.Max(x,Math.Min(u,(j+1)*step));
                            lo=y+(v-y)*((left-x)/(u-x));
                            hi=y+(v-y)*((right-x)/(u-x));
                        }
                        top[j]=Math.Max(top[j],Math.Max(lo,hi)+gap+lift);
                        bottom[j]=Math.Min(bottom[j],Math.Min(lo,hi));
                    }
                }
            }
            // A central full-height span wider than half the part cannot
            // interlock at any of the shifts below (including rounded boxes).
            if (Enumerable.Range(bins/4,bins/2+1).All(i=>bottom[i]<=0 && top[i]>=height+gap))
                return (0,height+gap,false);
            double minPitch=mixed?height+gap-(row.Min(b=>swap?b.W:b.H)+gap)*.5:(height+gap)*.5;
            double shift=0, pitch=height+gap;
            for (int k=0;k<=bins/2 && width+k*step<=available;k++)
            {
                // Both directions must clear. Rows two apart line up again.
                double dy=minPitch;
                for (int j=k;j<bins && dy<pitch;j++)
                    dy=Math.Max(dy,Math.Max(top[j]-bottom[j-k],top[j-k]-bottom[j]));
                if (dy<pitch-1e-9 && (width+gap+k*step)*dy < (width+gap+shift)*pitch)
                {
                    shift=k*step;
                    pitch=dy;
                }
            }
            int offset=(int)Math.Round(shift/step);
            for (int j=0;j<offset;j++)
            {
                int other=bins-offset+j;
                if (top[j]-bottom[other]>pitch || top[other]-bottom[j]>pitch)
                    return (shift,pitch,false);
            }
            return (shift,pitch,true);
        }

        void Stagger(Box[] parts, Box[] stock, int[] starts, double[] points, double[] angles,
            double gap, double margin,
            bool swap, Func<bool> cancelled)
        {
            if (parts==null || parts.Length==0 || parts.Length>1024 || gap<0 || margin<0) return;
            double across=stock.Min(s=>swap?s.H:s.W)-2*margin;
            double along=stock.Min(s=>swap?s.W:s.H)-2*margin;
            // Combine equal-size silhouettes so every member fits, even
            // when groups have different origins or mirrored profiles.
            // A shared shift is safe across neighboring identical columns
            // only if the wrapped portion of the silhouette also clears.
            var patterns=new List<(Box[] row,double w,double h,double shift,double pitch,int size,bool share)>();
            var rows=parts.GroupBy(p=>Ordered ? (double)p.Group : Math.Round(p.W,6))
                .SelectMany(g=>g.GroupBy(p=>Math.Round(p.H,6)));
            foreach (var group in rows)
            {
                if (cancelled()) return;
                var row=group.ToArray();
                double w=row.Max(b=>swap?b.H:b.W), h=row.Max(b=>swap?b.W:b.H);
                double shift=0, pitch=h+gap;
                bool share=false;
                if (row.Length>1 && w<=across && 1.5*h<=along)
                    (shift,pitch,share)=Pattern(row,starts,points,swap,w,h,gap,across);
                int size=pitch<h+gap ? 1+(int)Math.Min(row.Length-1,Math.Floor((along-h)/pitch)) : 1;
                patterns.Add((row,w,h,shift,pitch,size,share));
            }
            int largest=patterns.Max(p=>p.size);
            if (largest<2) return;
            Pack(largest,false);
            if (patterns.Any(p=>p.share && p.size>1 && p.row.Length>=2*p.size)) Pack(largest,true);
            for (int cap=2;cap<largest && cap<=6 && used>1;cap++) Pack(cap,false);

            // A partial stack need not travel as a single rectangle. Reserve
            // complete stacks, fill the bands above them, then re-bin the
            // resulting blocks. Also try splitting one wide bank at a time.
            if (!Ordered && used>1 && patterns.Any(p=>p.row.Length%p.size!=0))
            {
                Pack(largest,true,true);
                foreach (int split in Enumerable.Range(0,patterns.Count)
                    .Where(i=>patterns[i].share && patterns[i].size>1 &&
                              patterns[i].row.Length>=2*patterns[i].size)
                    .OrderByDescending(i=>patterns[i].w).Take(16))
                {
                    if (cancelled() || used==1) break;
                    Pack(largest,true,true,split);
                }
            }

            // Try columns of two related sizes. A common silhouette puts
            // their top and bottom edges in the same reference frame. This
            // lets tabs mesh at a change of profile as well as within a run.
            if (!Ordered && used>1 && patterns.Count>1)
            {
                var pairs=new List<(int a,int b,int na,int nb,double shift,double overlap,bool share,double score)>();
                var choices=Enumerable.Range(0,patterns.Count).Where(i=>patterns[i].size>1)
                    .OrderBy(i=>patterns[i].w).ToArray();
                for (int i=0;i<choices.Length && pairs.Count<32;i++)
                for (int j=i+1;j<choices.Length && j<=i+4;j++)
                {
                    if (cancelled()) return;
                    int a=choices[i],b=choices[j];
                    var u=patterns[a]; var v=patterns[b];
                    if (u.w<v.w*.85 || Math.Abs(u.h-v.h)<1e-7) continue;
                    double h=Math.Max(u.h,v.h);
                    var common=Pattern(u.row.Concat(v.row).ToArray(),starts,points,swap,v.w,h,gap,across,true);
                    double overlap=h+gap-common.pitch;
                    if (overlap<=0) continue;
                    double bestScore=0;
                    int first=0,second=0;
                    for (int na=1;na<=Math.Min(32,u.size);na++)
                    for (int nb=1;nb<=Math.Min(32,v.size);nb++)
                    {
                        double length=na*u.h+nb*v.h+(na+nb-1)*(gap-overlap);
                        if (length>along) break;
                        double score=(na*u.w*(u.h+gap-overlap)+nb*v.w*(v.h+gap-overlap))/(v.w*along);
                        if (score>bestScore) { bestScore=score; first=na; second=nb; }
                    }
                    if (bestScore>0)
                        pairs.Add((a,b,first,second,common.shift,overlap,common.share,bestScore));
                }
                pairs=pairs.OrderByDescending(p=>p.score).ToList();
                foreach (var pair in pairs.Take(12))
                {
                    Pack(largest,true,true,-1,new[]{pair});
                    Pack(largest,false,true,-1,new[]{pair});
                }
                var compatible=pairs.Where(p=>p.share).ToList();
                if (compatible.Count>1)
                {
                    int shortlist=Math.Min(8,compatible.Count);
                    // A high-scoring pair can consume a part needed by two other
                    // columns. Compare bounded alternatives with one or two pairs omitted.
                    for (int limit=1;limit<=6;limit++)
                    {
                        Pack(largest,true,true,-1,compatible,limit);
                        for (int i=0;i<shortlist;i++)
                        for (int j=i;j<shortlist;j++)
                        {
                            if (cancelled()) return;
                            Pack(largest,true,true,-1,compatible.Where((p,k)=>k!=i && k!=j),limit);
                        }
                    }
                }
                if (pairs.Count>1)
                {
                    Pack(largest,true,true,-1,pairs);
                    Pack(largest,false,true,-1,pairs);
                }
            }

            void Pack(int cap,bool combine,bool refill=false,int split=-1,
                IEnumerable<(int a,int b,int na,int nb,double shift,double overlap,bool share,double score)> pairs=null,int limit=int.MaxValue)
            {
                if (cancelled()) return;
                Pass(pairs!=null ? "Mixed strips" : "Staggered strips");
                var blocks=new List<Box>();
                var members=new List<(Box part,double x,double y,int block)>();
                var tails=new List<(int pattern,int start,double height)>();
                var bands=new List<(double width,double y,double cursor)>();

                void Add(Box part,double x,double y,int id)
                    => members.Add((part,swap?y:x,swap?x:y,id));

                void Stack(int index,int start,int count,int columns)
                {
                    var p=patterns[index];
                    double bw=columns*(p.w+gap)-gap+(count>1?p.shift:0);
                    double bh=p.h+(count-1)*p.pitch;
                    for (int c=0;c<columns;c++)
                        for (int j=0;j<count;j++)
                            Add(p.row[start++],c*(p.w+gap)+(j%2)*p.shift,j*p.pitch,blocks.Count);
                    blocks.Add(new Box{W=swap?bh:bw,H=swap?bw:bh,Group=blocks.Count});
                    if (refill) bands.Add((bw,bh+gap,0));
                }

                var taken=new int[patterns.Count];

                if (pairs!=null) foreach (var pair in pairs)
                {
                    var u=patterns[pair.a]; var v=patterns[pair.b];
                    int copies=Math.Min((u.row.Length-taken[pair.a])/pair.na,
                                        (v.row.Length-taken[pair.b])/pair.nb);

                    while (copies>0)
                    {
                        int cols=1;
                        if (combine && pair.share)
                            while (cols<limit && cols<copies && (cols+1)*(v.w+gap)-gap+pair.shift<=across) cols++;
                        double height=0;
                        for (int col=0;col<cols;col++)
                        {
                            double y=0;
                            for (int k=0;k<pair.na+pair.nb;k++)
                            {
                                int index=k<pair.na?pair.a:pair.b;
                                var p=patterns[index];
                                var part=p.row[taken[index]++];
                                double x=col*(v.w+gap)+(v.w-(swap?part.H:part.W))*.5+(k%2)*pair.shift;
                                Add(part,x,y,blocks.Count);
                                height=y+p.h;
                                y=height+gap-pair.overlap;
                            }
                        }
                        double width=cols*(v.w+gap)-gap+pair.shift;
                        blocks.Add(new Box{W=swap?height:width,H=swap?width:height,Group=blocks.Count});
                        if (refill) bands.Add((width,height+gap,0));
                        copies-=cols;
                    }
                }
                for (int index=0;index<patterns.Count;index++)
                {
                    var p=patterns[index];
                    for (int i=taken[index];i<p.row.Length;)
                    {
                        int count=Math.Min(cap,Math.Min(p.size,p.row.Length-i));
                        if (refill && count<p.size)
                        {
                            tails.Add((index,i,p.h+(count-1)*p.pitch));
                            break;
                        }
                        int columns=1;
                        if (combine && index!=split && p.share && count>1)
                            while (columns<limit && (columns+1)*count<=p.row.Length-i &&
                                (columns+1)*(p.w+gap)-gap+p.shift<=across) columns++;
                        Stack(index,i,count,columns);
                        i+=count*columns;
                    }
                }

                foreach (var tail in tails.OrderByDescending(t=>Math.Round(t.height,6)).ThenBy(t=>patterns[t.pattern].w))
                {
                    var p=patterns[tail.pattern];
                    for (int i=tail.start;i<p.row.Length;i++)
                    {
                        if (cancelled()) return;
                        // Prefer the shallowest usable band, then the tightest width.
                        int id=-1;
                        double top=0,remaining=0;
                        for (int j=0;j<bands.Count;j++)
                        {
                            var band=bands[j];
                            double room=band.width-band.cursor;
                            if (room<p.w || band.y+p.h>along) continue;
                            if (id>=0 && (band.y<top || (band.y==top && room>=remaining))) continue;
                            id=j;
                            top=band.y;
                            remaining=room;
                        }
                        if (id<0)
                        {
                            Stack(tail.pattern,i,p.row.Length-i,1);
                            break;
                        }
                        var slot=bands[id];
                        Add(p.row[i],slot.cursor,slot.y,id);
                        bands[id]=(slot.width,slot.y,slot.cursor+p.w+gap);
                        var block=blocks[id];
                        if (swap) block.W=Math.Max(block.W,slot.y+p.h);
                        else block.H=Math.Max(block.H,slot.y+p.h);
                        blocks[id]=block;
                    }
                }
                var boxes=blocks.ToArray();
                Evaluate(StripPacking.Best(boxes,stock,gap,margin,Ordered));
                if (used>1)
                    Evaluate(RectangularPacking.Solve(RectangularPacking.Method.Box,boxes,
                        stock,gap,margin,new bool[boxes.Length],Ordered,cancelled));

                void Evaluate(Layout packed)
                {
                    if (packed==null) return;
                    var last=packed.Sheet.Max();
                    var end=Enumerable.Range(0,boxes.Length).Where(i=>packed.Sheet[i]==last).ToArray();
                    double area=end.Max(i=>packed.X[i]+boxes[i].W)*end.Max(i=>packed.Y[i]+boxes[i].H);
                    Consider(new Layout {
                        X=members.Select(m=>packed.X[m.block]+m.x-m.part.X).ToArray(),
                        Y=members.Select(m=>packed.Y[m.block]+m.y-m.part.Y).ToArray(),
                        Sheet=members.Select(m=>packed.Sheet[m.block]).ToArray(),
                        Angle=members.Select(m=>angles[m.part.Group]).ToArray(),
                        Group=members.Select(m=>m.part.Group).ToArray()
                    },pairs!=null?"mixed staggered strips":refill?"staggered strips + refill":"staggered strips",area);
                }
            }
        }

        internal Layout Solve(NfpParams config, Func<bool> cancelled)
        {
            best = null;
            Strategy = null;
            passes = 0;
            score = "";
            Progress = "Preparing strips";
            used = Sheets.Length+1;
            if (cancelled()) return null;
            int minimumSheets = 1;
            var stock = Voids.All(v=>v==0) ? StripPacking.Read(Sheets,StockXY,null) : null;
            var groups = Enumerable.Range(0,Counts.Length).ToArray();
            var starts = new int[Counts.Length];
            for (int i=1;i<starts.Length;i++) starts[i]=starts[i-1]+2*Counts[i-1];
            bool uniform=stock != null && stock.Length>0 && stock.All(s=>
                Math.Abs(s.W-stock[0].W)<=1e-8 && Math.Abs(s.H-stock[0].H)<=1e-8);
            sheetArea=uniform ? stock[0].W*stock[0].H : 0;
            double Area(double[] points,int k,int count)
            {
                double sum=0;
                for (int v=1;v<count-1;v++)
                {
                    int j=k+2*v;
                    sum+=(points[j]-points[k])*(points[j+3]-points[k+1])-
                         (points[j+1]-points[k+1])*(points[j+2]-points[k]);
                }
                return Math.Abs(sum)*.5;
            }
            areas=new double[Counts.Length];
            double solid=0;
            int hole=0,offset=0;
            foreach (int g in groups)
            {
                areas[g]=Area(XY,starts[g],Counts[g]);
                if (Holes[g]==0) solid+=areas[g]*Qty[g];
                for (int i=0;i<Holes[g];i++)
                {
                    int n=HoleSizes[hole++];
                    areas[g]-=Area(HoleXY,offset,n);
                    offset+=2*n;
                }
                if (NetAreas!=null && NetAreas[g]>0) areas[g]=NetAreas[g];
            }
            Layout Finish()
            {
                if (best==null || Ordered || !uniform || used<=1) return best;
                HybridSheetFill.Fill(best,stock,starts,Counts,XY,areas,config.sheetSpacing,
                    config.spacing,cancelled,phase=>Progress=$"Pass {passes} | {phase}{score}");
                return cancelled()?null:best;
            }
            if (uniform)
            {
                var rotations=StripPacking.ResolveRotations(Rotations,config.rotations);
                foreach (var (points,angles) in StripPacking.Orientations(Counts,XY,rotations,
                    stock[0],config.sheetSpacing,config.tryAllRotations!=0,cancelled))
                {
                    var all=StripPacking.Read(Counts,points,Qty,true);
                    foreach (bool swap in new[]{false,true})
                        Stagger(all,stock,starts,points,angles,config.spacing,config.sheetSpacing,swap,cancelled);
                }
                if (cancelled()) return null;
                bool regular=Holes.All(h=>h==0) && StripPacking.Read(Counts,XY,Qty)!=null;
                Pass("Strip envelopes");
                var strips=StripPacking.SolveOriented(7,Counts,XY,Qty,rotations,stock,
                    config.spacing,config.sheetSpacing,Ordered,config.tryAllRotations!=0,cancelled);
                Consider(strips,regular?"strips":"envelopes");
                if (regular)
                {
                    if (best != null) return Finish();
                }
                else
                {
                    // Skip a full re-solve when even the solid part area rules out
                    // saving another sheet. Ignore holed parts for a conservative bound.
                    minimumSheets=Math.Max(1,(int)Math.Ceiling(solid/stock.Max(s=>s.W*s.H)-1e-9));

                    var fixedGroups = new bool[Counts.Length];

                    foreach (int g in groups)
                    {
                        if (Holes[g]!=0) continue;
                        var outline = new double[2*Counts[g]];
                        Array.Copy(XY,starts[g],outline,0,outline.Length);
                        var row = StripPacking.Read(new[]{Counts[g]},outline,new[]{Qty[g]});
                        if (row==null) continue;
                        fixedGroups[g]=true;

                    }
                    var rest=groups.Where(g=>!fixedGroups[g]).ToArray();
                    // Locking an arbitrary subset would change an explicit group order.
                    if (!Ordered && (best==null || used>minimumSheets) && rest.Length<groups.Length && rest.Length>0 && !cancelled())
                    {
                        var fixedQty=groups.Select(g=>fixedGroups[g]?Qty[g]:0).ToArray();
                        Pass("Fixed strips");
                        var pinned=StripPacking.SolveOriented(7,Counts,XY,fixedQty,rotations,stock,
                            config.spacing,config.sheetSpacing,false,config.tryAllRotations!=0,cancelled,out var boxes);
                        if (pinned!=null)
                        {
                            var blocked=new int[Sheets.Length];
                            var corners=new List<double>();
                            for(int s=0;s<Sheets.Length;s++)
                                for(int k=0;k<boxes.Length;k++)
                                {
                                    if(pinned.Sheet[k]!=s) continue;
                                    var b=boxes[k];
                                    double x=b.X+pinned.X[k], y=b.Y+pinned.Y[k];
                                    blocked[s]++;
                                    corners.AddRange(new[]{x,y,x+b.W,y,x+b.W,y+b.H,x,y+b.H});
                                }
                            // Only hole-free parts were pinned, so the original flattened
                            // part-hole arrays already correspond to the remaining groups.
                            var fill=Nest(config,rest,starts,blocked,Enumerable.Repeat(4,boxes.Length).ToArray(),corners.ToArray());
                            if(fill!=null)
                            {
                                var mixed=new Layout {
                                    X=pinned.X.Concat(fill.X).ToArray(), Y=pinned.Y.Concat(fill.Y).ToArray(),
                                    Group=pinned.Group.Concat(fill.Group).ToArray(),
                                    Sheet=pinned.Sheet.Concat(fill.Sheet).ToArray(),
                                    Angle=pinned.Angle.Concat(fill.Angle).ToArray()
                                };
                                Consider(mixed,"strips + NFP");
                            }
                        }
                    }
                }
            }

            // Releasing the rectangles can recover space for a large concave part.
            // A complete one-sheet result cannot improve on sheet count.
            if ((best==null || used>minimumSheets) && !cancelled())
                Consider(Nest(config,groups,starts,Voids,VoidSizes,VoidXY),"full NFP");
            return Finish();
        }

        Layout Nest(NfpParams cfg,int[] groups,int[] starts,int[] voids,int[] sizes,double[] vertices)
        {
            int[] Select(int[] values) => groups.Select(g=>values[g]).ToArray();
            var rotations=StripPacking.ResolveRotations(Select(Rotations),cfg.rotations);
            var qty=Select(Qty);
            int n=qty.Sum();
            var points=new List<double>();
            foreach(int g in groups)
                for(int j=0;j<2*Counts[g];j++) points.Add(XY[starts[g]+j]);
            var counts=Sheets.ToList();
            var sheetXY=StockXY.ToList();
            RectangularPacking.RequirePolygonPath(counts,sheetXY);
            var layout=new Layout { X=new double[n],Y=new double[n],Angle=new double[n],
                                    Sheet=new int[n],Group=new int[n] };
            cfg.placementType=1; // Gravity favors a narrow occupied strip.
            Pass(groups.Length==Counts.Length ? "Full NFP" : "Partial NFP");
            int placed;
            NativeRunning=true;
            try
            {
                placed=NfpNestWrapper.nfp_nest(groups.Length,Select(Counts),points.ToArray(),qty,
                    rotations,Select(Holes),HoleSizes,HoleXY,Sheets.Length,counts.ToArray(),
                    sheetXY.ToArray(),voids,sizes,vertices,ref cfg,layout.X,layout.Y,layout.Angle,
                    layout.Sheet,layout.Group,out _,out _);
            }
            finally { NativeRunning=false; }
            if(placed!=n) return null;
            for(int i=0;i<n;i++)
            {
                int g=layout.Group[i];
                if(g<0 || g>=groups.Length || --qty[g]<0 || layout.Sheet[i]<0 || layout.Sheet[i]>=Sheets.Length)
                    return null;
                layout.Group[i]=groups[g];
            }
            return layout;
        }
    }
}
