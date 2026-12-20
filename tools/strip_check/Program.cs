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
foreach(int i in new[]{7,11,1,8,6,0,2,9,3,4,5,10,7})
{
    foreach(string value in new[]{i.ToString(),packing.ChoiceLabels[i]})
        if(opennest_2.NestOptionCatalog.ApplyTokens(options,new[]{"placement_type "+value}).Count!=0 ||
           packing.SelectedIndex!=i) throw new Exception("Packing selection failed");
}
Console.Error.WriteLine("Packing selections 0 through 11 passed");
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
var allowed=new[]{Enumerable.Range(0,12).ToArray(),Enumerable.Range(0,7).ToArray(),new[]{0,1,3,6},new[]{7,8,9,10}};
foreach(var rows in new[]{menu,wired})
{
    var engineChoice=rows.Single(o=>o.Key=="nesting_engine");
    var placementChoice=rows.Single(o=>o.Key=="placement_type");
    for(int e=0;e<allowed.Length;e++){
        engineChoice.SelectedIndex=e;
        var visible=Enumerable.Range(0,placementChoice.ChoiceTokens.Count)
            .Where(k=>opennest_2.NestOptionCatalog.ShowChoice(rows,"placement_type",k)).ToArray();
        if(!visible.Select(k=>int.Parse(placementChoice.ChoiceTokens[k])).SequenceEqual(allowed[e]))
            throw new Exception("Filtered method IDs changed");
        Console.Error.WriteLine(engineChoice.ChoiceLabels[e]+" -> "+string.Join(", ", visible.Select(k=>placementChoice.ChoiceLabels[k])));
    }
}
int combinations=0;
for(int e=0;e<4;e++)
for(int p=0;p<12;p++)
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
var hybridConfig=new NfpNest.NfpParams{rotations=1,mode=1,clipperScale=10000000,curveTolerance=.01,
    exactNfp=1,populationSize=4,generations=3,tryAllRotations=1,seed=17};
var hybrid=new HybridStripPacking{
    Counts=counts, XY=coords, Qty=new[]{30,30,30},Rotations=new int[3],
    Holes=new int[3], HoleSizes=Array.Empty<int>(), HoleXY=Array.Empty<double>(),
    Sheets=Enumerable.Repeat(4,6).ToArray(),Voids=new int[6],VoidSizes=Array.Empty<int>(),VoidXY=Array.Empty<double>(),
    StockXY=Enumerable.Range(0,6).SelectMany(_=>new double[]{0,0,20,0,20,12,0,12}).ToArray()
};
if(OperatingSystem.IsWindows())
{
    int tested=0;

    foreach(int engine in Enumerable.Range(0,4))
    foreach(int placement in Enumerable.Range(0,12))
    foreach(int tight in Enumerable.Range(0,5))
    foreach(int all in new[]{0,1})
    foreach(int gridCount in new[]{4,1,2,8})
    {
        if(RectangularPacking.Incompatible(engine,placement,tight)!=null) continue;
        bool diagonal=gridCount==8;
        double width=diagonal?12:20;
        double[] profile=diagonal?new double[]{0,0,13,0,13,1,0,1}:new double[]{-7,3,-2,3,-2,21,-7,21};
        var cfg=hybridConfig;
        cfg.rotations=gridCount==4?4:8;
        cfg.tryAllRotations=all;
        cfg.placementType=placement;
        cfg.compactionPasses=tight==3?3:0;
        var rot=StripPacking.ResolveRotations(new[]{gridCount==4?0:gridCount},cfg.rotations);
        var nv=new System.Collections.Generic.List<int>{4};
        var verts=new System.Collections.Generic.List<double>{0,0,20,0,20,12,0,12};
        verts[2]=verts[4]=width;
        var sheets=new[]{new StripPacking.Box{W=width,H=12}};
        StripPacking.Layout result;
        if(placement==11)
        {
            var job=new HybridStripPacking{
                Counts=new[]{4},Qty=new[]{1},XY=profile,Rotations=rot,Holes=new int[1],
                HoleSizes=Array.Empty<int>(),HoleXY=Array.Empty<double>(),
                Sheets=nv.ToArray(),StockXY=verts.ToArray(),Voids=new int[1],
                VoidSizes=Array.Empty<int>(),VoidXY=Array.Empty<double>()};
            result=job.Solve(cfg,()=>false);
        }
        else if(engine==2 || placement>=7)
            result=StripPacking.SolveOriented(placement,new[]{4},profile,new[]{1},rot,sheets,
                0,0,false,all==1,()=>false);
        else
        {
            if(engine==1 || tight==3 || gridCount==2 || diagonal) RectangularPacking.RequirePolygonPath(nv,verts);
            var x=new double[1]; var y=new double[1]; var angle=new double[1];
            var sheet=new int[1]; var group=new int[1];
            int placed=placement>=3 ?
                NfpNest.NfpNestWrapper.nfp_nest_at(1,new[]{4},profile,new[]{1},rot,new int[1],null,null,
                    1,nv.ToArray(),verts.ToArray(),new int[1],null,null,ref cfg,x,y,angle,sheet,group,out _,out _,0,0,0) :
                NfpNest.NfpNestWrapper.nfp_nest(1,new[]{4},profile,new[]{1},rot,new int[1],null,null,
                    1,nv.ToArray(),verts.ToArray(),new int[1],null,null,ref cfg,x,y,angle,sheet,group,out _,out _);
            result=placed==1 ? new StripPacking.Layout{X=x,Y=y,Angle=angle,Sheet=sheet,Group=group} : null;
        }
        string label=$"Engine {engine}, placement {placement}, tightening {tight}, all {all}, count {gridCount}";
        if((result!=null)!=(gridCount>=4)) throw new Exception("Rotation constraint failed "+label);
        tested++;
        if(result==null) continue;
        RectangularPacking.Compact(tight,sheets,new[]{4},profile,result,0,0,()=>false);
        double theta=result.Angle[0]*Math.PI/180;
        if(Math.Abs(Math.Abs(Math.Cos(theta))-(diagonal?Math.Sqrt(.5):0))>1e-5)
            throw new Exception("Unexpected angle "+label);
        for(int j=0;j<profile.Length;j+=2)
        {
            double x=result.X[0]+profile[j]*Math.Cos(theta)-profile[j+1]*Math.Sin(theta);
            double y=result.Y[0]+profile[j]*Math.Sin(theta)+profile[j+1]*Math.Cos(theta);
            if(x<-.0001 || y<-.0001 || x>width+.0001 || y>12.0001)
                throw new Exception("Rotated part outside stock "+label);
        }
    }
    Console.Error.WriteLine($"Verified {tested} rotation cases across supported menu combinations");
}
{
    var square=new[]{new StripPacking.Box{W=10,H=10}};
    var mixedTurns=StripPacking.SolveOriented(7,new[]{4},new double[]{0,0,6,0,6,4,0,4},
        new[]{3},new[]{4},square,0,0,false,true,()=>false);
    if(mixedTurns==null || mixedTurns.Angle.Distinct().Count()!=2)
        throw new Exception("Strip packing must mix orientations within a group");
    double[] bar={0,0,12,0,12,1,0,1};
    foreach(int method in new[]{0,1,3,6,7,8,9,10})
    foreach(bool search in new[]{false,true})
    {
        var diag=StripPacking.SolveOriented(method,new[]{4},bar,new[]{1},new[]{8},square,
            0,0,false,search,()=>false);
        if(diag==null || Math.Abs(diag.Angle[0]%90-45)>1e-7)
            throw new Exception("Expected diagonal fit for "+method);
        RectangularPacking.Compact(4,square,new[]{4},bar,diag,0,0,()=>false);
        double rad=diag.Angle[0]*Math.PI/180;
        for(int j=0;j<bar.Length;j+=2)
        {
            double x=bar[j]*Math.Cos(rad)-bar[j+1]*Math.Sin(rad)+diag.X[0];
            double y=bar[j]*Math.Sin(rad)+bar[j+1]*Math.Cos(rad)+diag.Y[0];
            if(Math.Min(x,y)<-1e-6 || Math.Max(x,y)>10.000001)
                throw new Exception("Diagonal bounds "+method);
        }
    }
    Console.Error.WriteLine("Mixed strip rotations and diagonal bounds verified");
}
var rectangleConfig=hybridConfig;
rectangleConfig.rotations=4;
var turned=hybrid.Solve(rectangleConfig,()=>false);
if(turned==null || turned.X.Length!=90 || turned.Sheet.Distinct().Count()>5)
    throw new Exception("Hybrid lost rectangular efficiency with turns");
hybrid.NetAreas=new double[]{12,12,6};
var filled=hybrid.Solve(hybridConfig,()=>false);
var loads=Enumerable.Range(0,5).Select(s=>Enumerable.Range(0,90)
    .Where(i=>filled.Sheet[i]==s).Sum(i=>hybrid.NetAreas[filled.Group[i]])).ToArray();
if(!loads.SequenceEqual(loads.OrderByDescending(v=>v)))
    throw new Exception("Hybrid did not fill earlier sheets first");
if(hybrid.Strategy!="strips" || filled.Sheet.Distinct().Count()!=5 ||
    !filled.Group.SequenceEqual(b.Group) || filled.Angle.Any(t=>t!=0))
    throw new Exception("Hybrid changed part assignments or lost the five-sheet benchmark");
int moved=0;
for(int i=0;i<90;i++)
{
    var p=rounded[i];
    double x=filled.X[i]+p.X, y=filled.Y[i]+p.Y;
    if(x< -1e-8 || y< -1e-8 || x+p.W>20.0000001 || y+p.H>12.0000001)
        throw new Exception("Hybrid fill stock violation");
    if(Math.Abs(filled.X[i]-b.X[i])>1e-8 || Math.Abs(filled.Y[i]-b.Y[i])>1e-8) moved++;
    for(int j=0;j<i;j++)
    {
        var q=rounded[j];
        double u=filled.X[j]+q.X,v=filled.Y[j]+q.Y;
        if(filled.Sheet[i]==filled.Sheet[j] && x+p.W>u+1e-8 && u+q.W>x+1e-8 &&
            y+p.H>v+1e-8 && v+q.H>y+1e-8) throw new Exception("Hybrid fill collision");
    }
}
Console.Error.WriteLine($"Hybrid verified 90 parts on five sheets, {moved} positions changed");
// A rotated copy can fill the inside corner of an L even though their
// bounding boxes overlap. Keep both the requested part gap and stock margin.
{
    double[] outlines={0,0,8,0,8,2,2,2,2,8,0,8, 0,0,4,0,4,5,0,5};
    var corner=new StripPacking.Layout{X=new[]{.5,5.5},Y=new[]{.5,.5},Angle=new[]{0d,90d},
        Group=new[]{0,1},Sheet=new[]{0,1}};
    HybridSheetFill.Fill(corner,Enumerable.Repeat(new StripPacking.Box{W=9,H=9},2).ToArray(),
        new[]{0,12},new[]{6,4},outlines,new[]{28d,20d},.5,.25,()=>false);
    if(corner.Sheet[1]!=0 || corner.Angle[1]!=90 || corner.X[1]-5<2.75 || corner.Y[1]<2.75 ||
        corner.X[1]>8.5 || corner.Y[1]+4>8.5) throw new Exception("Hybrid corner fill");
}

// Removing donor parts leaves an isolated row and a far-right column.
// Rebuild just that last sheet, preserving each angle and group.
{
    var scattered=new StripPacking.Layout{
        X=new[]{.5,.5,19.5,12.5},Y=new[]{.5,7.5,.5,.5},
        Sheet=new[]{0,1,1,1},Group=new[]{0,1,1,1},Angle=new[]{0d,0d,90d,0d}};
    var sheets=Enumerable.Repeat(new StripPacking.Box{W=20,H=12},2).ToArray();
    HybridSheetFill.Fill(scattered,sheets,new[]{0,8},new[]{4,4},
        new double[]{0,0,19,0,19,11,0,11,0,0,4,0,4,2,0,2},new[]{209d,8d},.5,.25,()=>false);
    if(!scattered.Sheet.SequenceEqual(new[]{0,1,1,1}) || scattered.Angle[2]!=90 ||
        scattered.X[0]!=.5 || scattered.Y[0]!=.5) throw new Exception("Changed assignments during last-sheet rebuild");
    var rows=Enumerable.Range(1,3).OrderBy(i=>scattered.Y[i]).ToArray();
    double floor=.5;
    foreach(int i in rows)
    {
        double left=scattered.X[i]-(i==2?2:0);
        double top=scattered.Y[i]+(i==2?4:2);
        if(left<.5 || left+(i==2?2:4)>4.51 || scattered.Y[i]<floor || top>11.5)
            throw new Exception("Last-sheet clearance or offcut");
        floor=top+.25;
    }
}
Console.Error.WriteLine("Last-sheet rebuild verified with mixed angles and isolated pieces");
// The two upper parts came from separate strips. Joining the row leaves
// enough contiguous space to reclaim an eight-unit part from sheet two.
{
    var splitRow=new StripPacking.Layout{
        X=new[]{.5,.5,12,.5},Y=new[]{.5,5.75,5.75,.5},
        Sheet=new[]{0,0,0,1},Group=new[]{0,1,1,2},Angle=new double[4]};
    var sheets=Enumerable.Repeat(new StripPacking.Box{W=20,H=10},2).ToArray();
    HybridSheetFill.Fill(splitRow,sheets,new[]{0,8,16},new[]{4,4,4},
        new double[]{0,0,19,0,19,5,0,5, 0,0,5,0,5,3,0,3, 0,0,8,0,8,3,0,3},
        new[]{95d,15d,24d},.5,.25,()=>false);

    if(splitRow.Sheet.Any(s=>s!=0) || splitRow.X[2]<splitRow.X[1]+5.25 ||
        splitRow.X[3]<splitRow.X[2]+5.25 || splitRow.X[3]+8>19.5 ||
        splitRow.Y.Skip(1).Any(y=>y<5.75 || y>6.5))
        throw new Exception("Hybrid did not close the gap across adjacent strips");
}
Console.Error.WriteLine("Shared row across adjacent strips verified");
// Four tabbed panels fit by alternating their lateral offset. Also test a
// larger sheet where envelopes would fit, and the transposed orientation.
foreach (bool swap in new[]{false,true})
foreach (double length in new[]{22d,27d})
{
    double[] panel={0,1, 3,1, 3,0, 4,0, 4,1, 10,1, 10,5, 4,5, 4,6, 3,6, 3,5, 0,5};
    double[] Orient(double[] xy)=>xy.Select((v,i)=>swap?xy[i^1]:v).ToArray();
    var job=new HybridStripPacking {
        Counts=new[]{12,12}, Qty=new[]{2,2}, XY=Orient(panel.Concat(panel.Select(v=>v+30)).ToArray()),
        Rotations=new[]{1,1},Holes=new int[2],HoleSizes=Array.Empty<int>(),HoleXY=Array.Empty<double>(),
        Sheets=new[]{4},StockXY=Orient(new double[]{0,0,12,0,12,length,0,length}),
        Voids=new int[1],VoidSizes=Array.Empty<int>(),VoidXY=Array.Empty<double>()
    };
    var config=hybridConfig;
    config.spacing=.125;
    config.sheetSpacing=.25;
    var layout=job.Solve(config,()=>false);
    if(job.Strategy!="staggered strips" || !layout.Group.SequenceEqual(new[]{0,0,1,1}))
        throw new Exception("Hybrid missed a staggered strip");
    var u=swap?layout.Y:layout.X;
    var v=swap?layout.X:layout.Y;
    for(int i=0;i<4;i++)
    {
        double x=u[i]+30*layout.Group[i], y=v[i]+30*layout.Group[i];
        if(x<.25 || x+10>11.75 || Math.Abs(y-(.25+i*5.125))>1e-8 ||
           (i%2==1 ? x<1.375 : x!=.25))
            throw new Exception("Incorrect stagger, margin or tab clearance");
    }
}
Console.Error.WriteLine("Hybrid staggered panels verified in both directions and on sheet-count ties");
// Two short panels left over after a full stack fit separately above
// two taller stacks. A single two-panel block cannot use either band.
foreach (bool swap in new[]{false,true})
{
    double[] panel={0,1, 3,1, 3,0, 4,0, 4,1, 10,1, 10,5, 4,5, 4,6, 3,6, 3,5, 0,5};
    double[] Orient(double[] xy)=>xy.Select((v,i)=>swap?xy[i^1]:v).ToArray();
    var job=new HybridStripPacking {
        Counts=new[]{12,12},Qty=new[]{6,9},
        XY=Orient(panel.Concat(panel.Select((v,i)=>i%2==0?v:v/2)).ToArray()),
        Rotations=new[]{1,1},Holes=new int[2],HoleSizes=Array.Empty<int>(),HoleXY=Array.Empty<double>(),
        Sheets=new[]{4,4,4},StockXY=Enumerable.Range(0,3).SelectMany(_=>
            Orient(new double[]{0,0,12,0,12,20,0,20})).ToArray(),
        Voids=new int[3],VoidSizes=Array.Empty<int>(),VoidXY=Array.Empty<double>()
    };
    var config=hybridConfig;
    config.spacing=.125;
    config.sheetSpacing=.25;
    var layout=job.Solve(config,()=>false);
    if(job.Strategy!="staggered strips + refill" || layout.Sheet.Distinct().Count()!=3 ||
        layout.Angle.Any(angle=>angle!=0) || layout.Group.Count(g=>g==0)!=6 ||
        layout.Group.Count(g=>g==1)!=9)
        throw new Exception("Hybrid failed to refill shallow bands: "+job.Strategy);
    var along=swap?layout.X:layout.Y;
    var across=swap?layout.Y:layout.X;
    foreach(int sheet in layout.Sheet.Distinct())
    {
        var ids=Enumerable.Range(0,15).Where(i=>layout.Sheet[i]==sheet).OrderBy(i=>along[i]).ToArray();
        if(ids.Length!=4 && ids.Length!=7) throw new Exception("Incorrect stack length");
        for(int j=0;j<ids.Length;j++)
        {
            int i=ids[j];
            double h=layout.Group[i]==0?6:3;
            if(across[i]<.25 || across[i]+10>11.75 || along[i]<.25 || along[i]+h>19.75)
                throw new Exception("Refill out of bounds");
            if(j==0) continue;
            int prev=ids[j-1];
            bool same=layout.Group[i]==layout.Group[prev];
            if(along[i]-along[prev]<(same?h*5/6:6)+.125-1e-8 ||
                (same && Math.Abs(across[i]-across[prev])<1.125))
                throw new Exception("Refill spacing violation");
        }
    }
}
Console.Error.WriteLine("Hybrid refill verified for both strip directions");
// Unlike heights share the same tabs. Separate runs waste a tab depth
// at the boundary, preventing two columns of six from fitting the sheet.
foreach (bool swap in new[]{false,true})
{
    double[] Panel(double width,double height)=>new[]{0d,1,3,1,3,0,4,0,4,1,width,1,
        width,height-1,4,height-1,4,height,3,height,3,height-1,0,height-1};
    double[] Orient(double[] xy)=>xy.Select((v,i)=>swap?xy[i^1]:v).ToArray();
    var job=new HybridStripPacking {
        Counts=new[]{12,12},Qty=new[]{6,6},
        XY=Orient(Panel(9.9,6).Concat(Panel(10,4).Select(v=>v+30)).ToArray()),
        Rotations=new[]{1,1},Holes=new int[2],HoleSizes=Array.Empty<int>(),HoleXY=Array.Empty<double>(),
        Sheets=new[]{4},StockXY=Orient(new double[]{0,0,22.5,0,22.5,26.2,0,26.2}),
        Voids=new int[1],VoidSizes=Array.Empty<int>(),VoidXY=Array.Empty<double>()
    };
    var config=hybridConfig;
    config.spacing=.125;
    config.sheetSpacing=.25;
    var layout=job.Solve(config,()=>false);
    if(job.Strategy!="mixed staggered strips" || layout.Group.Count(g=>g==0)!=6 ||
        layout.Group.Count(g=>g==1)!=6 || layout.Angle.Any(t=>t!=0))
        throw new Exception("Mixed profile stack failed: "+job.Strategy);
    var rectangles=new System.Collections.Generic.List<(double x,double y,double w,double h)>();
    for (int i=0;i<12;i++)
    {
        int g=layout.Group[i];
        double x=(swap?layout.Y:layout.X)[i]+30*g,y=(swap?layout.X:layout.Y)[i]+30*g;
        double w=g==0?9.9:10,h=g==0?6:4;
        if (x<.25-1e-8 || y<.25-1e-8 || x+w>22.25 || y+h>25.95)
            throw new Exception("Mixed stack boundary");
        foreach (var r in rectangles)
        foreach (var p in new[]{(x,y+1,w,h-2),(x+3,y,1d,h)})
            if (p.Item1+p.Item3+.125>r.x+1e-8 && r.x+r.w+.125>p.Item1+1e-8 &&
                p.Item2+p.Item4+.125>r.y+1e-8 && r.y+r.h+.125>p.Item2+1e-8)
                throw new Exception("Mixed stack clearance");
        rectangles.Add((x,y+1,w,h-2));
        rectangles.Add((x+3,y,1,h));
    }
}
Console.Error.WriteLine("Mixed-height staggered strips verified with gaps, margins and both strip directions");
if(OperatingSystem.IsWindows())
{
    var mixed=new HybridStripPacking {
        Counts=new[]{3,4,3},XY=new double[]{0,0,5.6,0,0,7.8, 0,0,6,0,6,8,0,8, 5.6,7.8,0,7.8,5.6,0},
        Qty=new[]{1,1,1},Rotations=new[]{1,1,1},Holes=new int[3],HoleSizes=Array.Empty<int>(),HoleXY=Array.Empty<double>(),
        Sheets=new[]{4},StockXY=new double[]{0,0,12,0,12,9,0,9},Voids=new int[1],VoidSizes=Array.Empty<int>(),VoidXY=Array.Empty<double>()
    };
    var result=mixed.Solve(hybridConfig,()=>false);
    Console.Error.WriteLine($"Mixed job used {mixed.Strategy}");
    if(result==null || !result.Group.OrderBy(v=>v).SequenceEqual(new[]{0,1,2})) throw new Exception("Mixed job incomplete");
    if(mixed.Strategy!="strips + NFP") throw new Exception("Mixed pass did not fill the strip");
    int left=Array.IndexOf(result.Group,0), right=Array.IndexOf(result.Group,2), pinned=Array.IndexOf(result.Group,1);
    if(result.X[pinned]!=0 || result.Y[pinned]!=0 || result.Angle.Any(angle=>angle!=0))
        throw new Exception("Rectangle moved or orientation changed");
    foreach(int k in new[]{left,right})
        if(result.X[k]<6-1e-7 || result.X[k]>6.4000001 || result.Y[k]<-1e-7 || result.Y[k]>1.2000001)
            throw new Exception("Triangle crosses a strip or sheet edge");
    if ((result.X[right]-result.X[left])/5.6+(result.Y[right]-result.Y[left])/7.8 < -1e-7)
        throw new Exception("Triangle interiors overlap");
    mixed.Counts=new[]{3,3};
    mixed.XY=mixed.XY.Take(6).Concat(mixed.XY.Skip(14)).ToArray();
    mixed.Qty=new[]{1,1}; mixed.Rotations=new[]{1,1}; mixed.Holes=new int[2];
    mixed.StockXY=new double[]{0,0,6,0,6,9,0,9};
    if(mixed.Solve(hybridConfig,()=>false)==null || mixed.Strategy!="full NFP")
        throw new Exception("Irregular pair failed to interlock");
    mixed.Counts=new[]{4}; mixed.XY=new double[]{0,0,2,0,2,2,0,2};
    mixed.Qty=new[]{2}; mixed.Rotations=new[]{1}; mixed.Holes=new int[1];
    mixed.Sheets=new[]{6}; mixed.StockXY=new double[]{0,0,10,0,10,3,4,3,4,9,0,9};
    var irregular=mixed.Solve(hybridConfig,()=>false);
    if(irregular==null || mixed.Strategy!="full NFP") throw new Exception("L stock");
    for(int i=0;i<2;i++)
        if(irregular.X[i]>2.000001 && irregular.Y[i]>1.000001) throw new Exception("L stock notch");
    mixed.Sheets=new[]{4}; mixed.StockXY=new double[]{0,0,9,0,9,9,0,9};
    mixed.Voids=new[]{1}; mixed.VoidSizes=new[]{4}; mixed.VoidXY=new double[]{1,1,1,6,6,6,6,1};
    var holed=mixed.Solve(hybridConfig,()=>false);
    if(holed==null || mixed.Strategy!="full NFP") throw new Exception("Stock with hole");
    for(int i=0;i<2;i++)
        if(holed.X[i]<5.999999 && holed.Y[i]<5.999999) throw new Exception("Stock void overlap");
    Console.Error.WriteLine("Verified mixed strip fill, interlocking triangles, L stock and sheet cutout");
}
{
    var stockArea=opennest_2.NestMetrics.NetArea(new System.Collections.Generic.List<double>{-120,20},v=>v);
    var partArea=opennest_2.NestMetrics.NetArea(new System.Collections.Generic.List<double>{40,-10,-5},v=>v);
    int measured=0;
    var idsByGroup = new System.Collections.Generic.List<System.Collections.Generic.List<int>> {
        new(){0,0,2,-1}, new(){0}, new(){-1}
    };
    var percentages=opennest_2.NestMetrics.Utilization(new[]{stockArea,200d,50d},idsByGroup,
        group=>{measured++; return partArea;});
    if(measured!=2 || !percentages.SequenceEqual(new[]{75d,0d,50d}))
        throw new Exception("Utilization failed for holes, copies, unplaced parts or skipped sheets");
    var times=new[]{TimeSpan.FromMilliseconds(38),TimeSpan.FromSeconds(2.51),TimeSpan.FromSeconds(75)};
    Console.Error.WriteLine("Sheet utilization verified: "+string.Join(", ",percentages)+" / elapsed: "+
        string.Join(", ",times.Select(opennest_2.NestMetrics.Duration)));
}
