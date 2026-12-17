using System;
using System.Linq;
using nest_lib;
var parts = StripPacking.Read(new[]{4,4,4},new double[]{0,0,6,0,6,2,0,2,0,0,4,0,4,3,0,3,0,0,3,0,3,2,0,2},new[]{30,30,30});
var stock = Enumerable.Repeat(new StripPacking.Box{W=20,H=12},6).ToArray();
var a = StripPacking.Try(parts,stock,.25,.125,5,false,false);
if(a==null || a.Sheet.Max()!=4) throw new Exception();
for(int i=0;i<90;i++){
    double x=a.X[i], y=a.Y[i], w=parts[i].W, h=parts[i].H;
    if(x<.125 || y<.125 || x+w>19.875 || y+h>11.875) throw new Exception();
    for(int j=0;j<i;j++)
        if(a.Sheet[i]==a.Sheet[j] && x+w+.25>a.X[j] && a.X[j]+parts[j].W+.25>x &&
            y+h+.25>a.Y[j] && a.Y[j]+parts[j].H+.25>y) throw new Exception();
    Console.WriteLine(FormattableString.Invariant($"{a.Sheet[i]},{w},{x},{y}"));
}
var rings = new[]{(6d,2d),(4d,3d),(3d,2d)}.Select(z =>
    nest_rhino_lib.polygon_offset.offset_ring(new[]{0d,z.Item1,z.Item1,0d},new[]{0d,0d,z.Item2,z.Item2},
    4,.125,false,nest_rhino_lib.polygon_offset.round_sagitta_target(.125,1.0/25.4))).ToArray();
var counts = rings.Select(r=>r[0].Length).ToArray();
var coords = rings.SelectMany(r=>r[0].Zip(r[1],(x,y)=>new[]{x,y}).SelectMany(v=>v)).ToArray();
var rounded = StripPacking.Read(counts,coords,new[]{30,30,30});
Console.Error.WriteLine($"Offset vertices {string.Join(",",counts)}, accepted {rounded != null}");
var b = StripPacking.Best(rounded,stock,0,0,false);
if (b == null || b.Sheet.Max()!=4) throw new Exception("Offset layout failed");
for(int i=0;i<90;i++){
    var p=rounded[i];
    double x=b.X[i]+p.X,y=b.Y[i]+p.Y;
    if(x<0 || y<0 || x+p.W>20 || y+p.H>12) throw new Exception();
    for(int j=0;j<i;j++){
        var q=rounded[j];
        double u=b.X[j]+q.X,v=b.Y[j]+q.Y;
        if(b.Sheet[i]==b.Sheet[j] && x+p.W>u+1e-9 && u+q.W>x+1e-9 &&
            y+p.H>v+1e-9 && v+q.H>y+1e-9) throw new Exception();
    }
}
Console.Error.WriteLine("Verified 90 parts on 5 sheets");

if (StripPacking.Best(rounded,stock.Take(4).ToArray(),0,0,false)!=null) throw new Exception("Insufficient stock");
var options=opennest_2.NestOptionCatalog.TrialOptions();
var packing=options.Single(o=>o.Key=="placement_type");
foreach(int i in new[]{7,1,8,6,0,2,9,3,4,5,10,7})
{
    foreach(string value in new[]{i.ToString(),packing.ChoiceLabels[i]})
        if(opennest_2.NestOptionCatalog.ApplyTokens(options,new[]{"placement_type "+value}).Count!=0 ||
           packing.SelectedIndex!=i) throw new Exception("Packing selection failed");
}
Console.Error.WriteLine("Packing selections 0 through 10 passed");
static int Check(RectangularPacking.Method mode, StripPacking.Box[] input, StripPacking.Box[] sheets,
                 double gap, double edge, bool[] turns, bool ordered)
{
    var result=RectangularPacking.Solve(mode,input,sheets,gap,edge,turns,ordered,()=>false);
    if(result==null) throw new Exception($"{mode} incomplete");
    var boxes=new StripPacking.Box[input.Length];
    const double eps=1e-8;
    for(int i=0;i<input.Length;i++)
    {
        var p=input[i];
        int s=result.Sheet[i];
        bool turn=result.Angle[i]==90;
        if ((turn && !turns[i]) || result.Group[i]!=p.Group || (ordered && i>0 && result.Sheet[i-1]>s))
            throw new Exception("Rotation, group or order");
        double x=result.X[i]+(turn ? -p.Y-p.H : p.X), y=result.Y[i]+(turn ? p.X : p.Y);
        double w=turn ? p.H : p.W, h=turn ? p.W : p.H;
        if (x<edge-eps || y<edge-eps || x+w>sheets[s].W-edge+eps || y+h>sheets[s].H-edge+eps)
            throw new Exception($"{mode} outside sheet {i} {x},{y} {w}x{h}");
        boxes[i]=new StripPacking.Box{X=x,Y=y,W=w,H=h};
        for(int j=0;j<i;j++){
            var q=boxes[j];
            if(s==result.Sheet[j] && x+w+gap>q.X+eps && q.X+q.W+gap>x+eps &&
                y+h+gap>q.Y+eps && q.Y+q.H+gap>y+eps)
                throw new Exception($"{mode} overlap {i} {j}");
        }
    }
    bool CanCut(StripPacking.Box[] subset)
    {
        if (subset.Length<=1) return true;
        foreach (bool vertical in new[]{true,false})
        {
            double Start(StripPacking.Box p)=>vertical ? p.X : p.Y;
            var sorted=subset.OrderBy(Start).ToArray();
            double end=double.NegativeInfinity;
            for(int k=1;k<sorted.Length;k++)
            {
                var p=sorted[k-1];
                end=Math.Max(end,Start(p)+(vertical ? p.W : p.H));
                if (end+gap<=Start(sorted[k])+eps)
                    return CanCut(sorted.Take(k).ToArray()) && CanCut(sorted.Skip(k).ToArray());
            }
        }
        return false;
    }
    foreach (int sheet in result.Sheet.Distinct())
    {
        var local=boxes.Where((box,i)=>result.Sheet[i]==sheet).ToArray();
        if (mode==RectangularPacking.Method.Guillotine && !CanCut(local))
            throw new Exception("No straight cut sequence");
        if (mode==RectangularPacking.Method.Shelf)
        {
            double top=0;
            foreach(var row in local.GroupBy(p=>Math.Round(p.Y,8)).OrderBy(g=>g.Key))
            {
                if(row.Key<top-eps) throw new Exception("Overlapping shelves");
                top=row.Max(p=>p.Y+p.H)+gap;
            }
        }
    }
    return result.Sheet.Max()+1;
}
foreach(var method in Enum.GetValues<RectangularPacking.Method>())
{
    var fixedTurns=new bool[90];
    int sheetsUsed=Check(method,rounded,stock,0,0,fixedTurns,false);
    int rotated=Check(method,rounded,stock,0,0,Enumerable.Repeat(true,90).ToArray(),false);
    if(((int)method>=8 && rotated!=5) || rotated>sheetsUsed) throw new Exception("Sheet count regression");
    Console.Error.WriteLine($"{method}: {sheetsUsed} sheets fixed, {rotated} with quarter turns");
    var tall=new[]{new StripPacking.Box{X=-7,Y=3,W=5,H=18}};
    Check(method,tall,stock,.25,.125,new[]{true},false);
    if(RectangularPacking.Solve(method,tall,stock,0,0,new[]{false},false,()=>false)!=null)
        throw new Exception("Forbidden turn");
    var rand=new Random(721);
    var many=Enumerable.Repeat(stock[0],30).ToArray();
    for(int trial=0;trial<40;trial++){
        var input=Enumerable.Range(0,30).Select(i=>new StripPacking.Box{
            X=rand.NextDouble()*10-5,Y=rand.NextDouble()*10-5,Group=i,
            W=rand.NextDouble()*8+1,H=rand.NextDouble()*7+1}).ToArray();
        Check(method,input,many,.17,.13,Enumerable.Range(0,30).Select(i=>i%2==0).ToArray(),trial%2==0);
    }
}
Console.Error.WriteLine("280 randomized layouts verified");
var wired=opennest_2.NestOptionCatalog.TrialOptions(true);
if (!wired.Take(wired.Count-2).Select(o=>o.Key).SequenceEqual(opennest_2.NestOptionCatalog.OpenNest2().Select(o=>o.Key))) throw new Exception("Changed legacy ports");
foreach(int engine in Enumerable.Range(0,4))
foreach(int tight in Enumerable.Range(0,5)){
    if(opennest_2.NestOptionCatalog.ApplyTokens(options,new[]{"nesting_engine "+engine,"tightening "+tight}).Count!=0 ||
       options.Single(o=>o.Key=="nesting_engine").SelectedIndex!=engine ||
       options.Single(o=>o.Key=="tightening").SelectedIndex!=tight) throw new Exception("Settings");
}
if(RectangularPacking.Incompatible(1,1,1)!=null || RectangularPacking.Incompatible(2,6,2)!=null ||
   RectangularPacking.Incompatible(3,10,1)!=null || RectangularPacking.Incompatible(1,3,3)==null)
    throw new Exception("Compatibility");
var rect=new double[]{0,0,3,0,3,2,0,2};
foreach(int mode in new[]{0,1,2,4}){
    var layout=new StripPacking.Layout{X=new[]{1d,13d,5d},Y=new[]{5d,6d,1d},Angle=new[]{0d,90d,0d},Sheet=new[]{0,0,1},Group=new int[3]};
    RectangularPacking.Compact(mode,stock,new[]{4},rect,layout,.25,.125,()=>false);
    if(mode==0){if(layout.X[0]!=1)throw new Exception();continue;}
    double x=layout.X[0],y=layout.Y[0],u=layout.X[1]-2,v=layout.Y[1];
    if(Math.Min(x,u)<.124999 || Math.Min(y,v)<.124999 || Math.Max(x+3,u+2)>19.875001 || Math.Max(y+2,v+3)>11.875001 ||
       (x+3.25>u && u+2.25>x && y+2.25>v && v+3.25>y) || layout.X[2]!=.125 || layout.Y[2]!=.125)
        throw new Exception("Tightening "+mode);
}
if(OperatingSystem.IsWindows()){
    var nv=new System.Collections.Generic.List<int>{4};
    var verts=new System.Collections.Generic.List<double>{0,0,20,0,20,12,0,12};
    RectangularPacking.RequirePolygonPath(nv,verts);
    foreach(int choice in new[]{0,1,2}){
        var p=new NfpNest.NfpParams{placementType=choice,rotations=1,mode=1,compactionPasses=3,
            clipperScale=10000000,curveTolerance=.01,exactNfp=1,populationSize=3,generations=2,tryAllRotations=1};
        var x=new double[6]; var y=new double[6];
        int placed=NfpNest.NfpNestWrapper.nfp_nest(1,new[]{4},rect,new[]{6},new[]{1},new int[1],null,null,
            1,nv.ToArray(),verts.ToArray(),new int[1],null,null,ref p,x,y,new double[6],new int[6],new int[6],out int used,out double fitness);
        if(placed!=6 || used!=1)throw new Exception("Native result "+placed);
        for(int i=0;i<6;i++){
            if(x[i]<-1e-6 || x[i]>17.000001 || y[i]<-1e-6 || y[i]>10.000001) throw new Exception("Native bounds");
            for(int j=0;j<i;j++)if(Math.Abs(x[i]-x[j])<2.999999 && Math.Abs(y[i]-y[j])<1.999999)throw new Exception("Native collision");
        }
        Console.Error.WriteLine($"NFP compaction passed for placement {choice}");
    }
}
int postCases=0;
foreach(var mode in new[]{1,2,4})
foreach(var method in Enum.GetValues<RectangularPacking.Method>())
{
    var layout=RectangularPacking.Solve(method,rounded,stock,0,0,Enumerable.Repeat(true,90).ToArray(),false,()=>false);
    int[] ids=layout.Sheet.ToArray(),groups=layout.Group.ToArray();
    double[] angles=layout.Angle.ToArray();
    RectangularPacking.Compact(mode,stock,counts,coords,layout,0,0,()=>false);
    if(!layout.Sheet.SequenceEqual(ids)||!layout.Group.SequenceEqual(groups)||!layout.Angle.SequenceEqual(angles))
        throw new Exception("Tightening changed part assignments");
    var boxes=rounded.Select((p,i)=>{
        bool turn=angles[i]==90;
        return new StripPacking.Box{X=layout.X[i]+(turn ? -p.Y-p.H : p.X),
            Y=layout.Y[i]+(turn ? p.X : p.Y),W=turn ? p.H : p.W,H=turn ? p.W : p.H};
    }).ToArray();
    for(int i=0;i<90;i++){
        var p=boxes[i];
        if(p.X< -1e-7 || p.Y< -1e-7 || p.X+p.W>20.0000001 || p.Y+p.H>12.0000001)
            throw new Exception("Tightening outside sheet");
        for(int j=0;j<i;j++){
            var q=boxes[j];
            if(ids[i]==ids[j] && p.X+p.W>q.X+1e-7 && q.X+q.W>p.X+1e-7 &&
                p.Y+p.H>q.Y+1e-7 && q.Y+q.H>p.Y+1e-7) throw new Exception("Tightening collision");
        }
    }
    postCases++;
}
Console.Error.WriteLine($"{postCases} tightened 90-part layouts verified");
var menu=opennest_2.NestOptionCatalog.TrialOptions();
var engineRow=menu.Single(o=>o.Key=="nesting_engine");
var placementRow=menu.Single(o=>o.Key=="placement_type");
var tighteningRow=menu.Single(o=>o.Key=="tightening");
var allowed=new[]{Enumerable.Range(0,11).ToArray(),Enumerable.Range(0,7).ToArray(),new[]{0,1,3,6},new[]{7,8,9,10}};
int combinations=0;
for(int e=0;e<4;e++)
for(int p=0;p<11;p++)
for(int t=0;t<5;t++)
{
    engineRow.SelectedIndex=e; placementRow.SelectedIndex=p; tighteningRow.SelectedIndex=t;
    if(opennest_2.NestOptionCatalog.ShowChoice(menu,"placement_type",p)!=allowed[e].Contains(p))
        throw new Exception("Incorrect placement menu");
    opennest_2.NestOptionCatalog.SyncPacking(menu);
    int expected=allowed[e].Contains(p)?p:e==3?7:1;
    bool compatible=t!=3 || (e<=1 && expected<=2);
    if(placementRow.SelectedIndex!=expected || tighteningRow.SelectedIndex!=(compatible?t:0) ||
       opennest_2.NestOptionCatalog.ShowChoice(menu,"tightening",t)!=compatible ||
       placementRow.EmitToken()!="placement_type "+expected ||
       !opennest_2.NestOptionCatalog.ShowChoice(menu,"batch",1))
        throw new Exception($"Menu filtering {e}/{p}/{t}");
    combinations++;
}
engineRow.SelectedIndex=2; placementRow.SelectedIndex=10;
opennest_2.NestOptionCatalog.SyncPacking(menu,new System.Collections.Generic.HashSet<string>{"placement_type"});
if(placementRow.SelectedIndex!=10) throw new Exception("Explicit wire was silently overridden");
Console.Error.WriteLine($"Verified {combinations} menu combinations and wired conflict handling");
