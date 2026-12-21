using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NfpNest;
using Rhino;
using Rhino.Geometry;

namespace nest_lib
{
    internal sealed class PackingMethodException : InvalidOperationException
    {
        public PackingMethodException(string message) : base(message) { }
    }

    // C++ DLL solver backend for rhino_example. Builds the same parts/sheets the managed engine uses,
    // calls nfp_nest.dll (Boost.Polygon NFP + GA), and writes the placement back into context.Polygons
    // (x, y, rotation, sheet) so get_results / the GH output assembly are reused verbatim.
    public partial class rhino_example
    {
        // NESTING ORDER | A null sequence enables automatic ordering.
        public int[] PartOrder { get; set; }
        public Point3d GravityPoint { get; set; } = Point3d.Unset;

        public int PackingEngine { get; set; }
        public int Tightening { get; set; }
        public string ManagedPackingName { get; private set; }

        public volatile string PackingProgress = "Preparing";

        private void run_cpp(nest_rhino_lib.nest_geo geometry)
        {
            // Build partsLocal (offset display geometry) + assign ids exactly like the managed path.
            ManagedPackingName = null;
            PackingProgress = "Preparing";
            context.init();

            int N = context.Polygons.Count;
            if (N == 0 || context.Sheets.Count == 0) return;

            // Sheet backdrop for the live preview (layout frame), matching the managed path.
            try { var ls = new List<Polyline>(); foreach (var s in context.Sheets) ls.AddRange(s.ToPolylines()); LiveSheets = ls; } catch { }

            // --- group part instances by source (identical geometry shares NFPs in the DLL) ---
            var srcOrder = new List<int>();
            var instancesBySource = new Dictionary<int, List<int>>();
            for (int i = 0; i < N; i++)
            {
                int s = (int)context.Polygons[i].source;
                if (!instancesBySource.TryGetValue(s, out var list))
                {
                    list = new List<int>();
                    instancesBySource[s] = list;
                    srcOrder.Add(s);
                }
                list.Add(i);
            }
            // NESTING ORDER | Send groups in the requested order and preserve output IDs.
            // Keep original source IDs for preview, transforms and copy lookup.
            if (PartOrder != null)
                srcOrder = new List<int>(PartOrder).FindAll(instancesBySource.ContainsKey);
            int G = srcOrder.Count;

            // --- part arrays (UN-offset XY geometry; the DLL applies the spacing offset internally) ---
            var pvc = new List<int>();
            var pxy = new List<double>();
            var pqty = new List<int>();
            var prot = new List<int>();   // per-part rotation-count override (0 = inherit)
            var phc = new List<int>();
            var phvc = new List<int>();
            var phxy = new List<double>();
            foreach (int s in srcOrder)
            {
                var rep = context.Polygons[instancesBySource[s][0]];
                pvc.Add(rep.Points.Length);
                foreach (var p in rep.Points) { pxy.Add(p.x); pxy.Add(p.y); }
                pqty.Add(instancesBySource[s].Count);
                prot.Add(Math.Max(0, rep.rotationCount));
                int nh = rep.children != null ? rep.children.Count : 0;
                phc.Add(nh);
                if (rep.children != null)
                    foreach (var h in rep.children)
                    {
                        phvc.Add(h.Points.Length);
                        foreach (var hp in h.Points) { phxy.Add(hp.x); phxy.Add(hp.y); }
                    }
            }

            // --- sheet arrays (normalized so each sheet's min-corner is at origin; we re-add the C#
            //     sheet's world position on output) ---
            var svc = new List<int>();
            var sxy = new List<double>();
            var shc = new List<int>();
            var shvc = new List<int>();
            var shxy = new List<double>();
            int S = context.Sheets.Count;
            var sheetOx = new double[S];
            var sheetOy = new double[S];
            for (int i = 0; i < S; i++)
            {
                var sh = context.Sheets[i];
                double minx = double.MaxValue, miny = double.MaxValue;
                foreach (var p in sh.Points) { if (p.x < minx) minx = p.x; if (p.y < miny) miny = p.y; }
                if (sh.Points.Length == 0) { minx = 0; miny = 0; }
                sheetOx[i] = minx; sheetOy[i] = miny;
                svc.Add(sh.Points.Length);
                foreach (var p in sh.Points) { sxy.Add(p.x - minx); sxy.Add(p.y - miny); }
                int nh = sh.children != null ? sh.children.Count : 0;
                shc.Add(nh);
                if (sh.children != null)
                    foreach (var h in sh.children)
                    {
                        shvc.Add(h.Points.Length);
                        foreach (var hp in h.Points) { shxy.Add(hp.x - minx); shxy.Add(hp.y - miny); }
                    }
            }

            // Managed choices run independently and never enter the native placement enum.
            var choice = SvgNest.Config.placementType;
            string mismatch = RectangularPacking.Incompatible(PackingEngine,(int)choice,Tightening);
            if (mismatch != null) throw new PackingMethodException(mismatch);
            bool post = Tightening == 1 || Tightening == 2 || Tightening == 4;
            var postStock = post ? StripPacking.Read(svc.ToArray(), sxy.ToArray(), null) : null;
            if (post && (postStock == null || shc.Exists(v=>v!=0)))
                throw new PackingMethodException("Jostle, Directional and Automatic require rectangular sheets without holes. Use None or NFP Compaction.");
            void Compact(StripPacking.Layout result)
            {
                if (post && !StopRequested)
                    RectangularPacking.Compact(Tightening,postStock,pvc.ToArray(),pxy.ToArray(),result,
                        SvgNest.Config.spacing,SvgNest.Config.sheetSpacing,()=>StopRequested);
            }
            var rotations=StripPacking.ResolveRotations(prot.ToArray(),SvgNest.Config.rotations);
            bool hybrid = choice == PlacementTypeEnum.hybridStrip;
            if (!hybrid && (PackingEngine == 2 || (int)choice >= (int)PlacementTypeEnum.stripPacking))
            {
                bool strip = choice == PlacementTypeEnum.stripPacking;
                var method = (RectangularPacking.Method)(int)choice;
                string name = strip ? "Strip Packing" : (PackingEngine == 2 ? "MaxRects / " : "") + method;
                if (shc.Exists(v => v != 0) || (strip && phc.Exists(v => v != 0)))
                    throw new PackingMethodException(name + " requires sheets without holes." +
                        (strip ? " Strip Packing also requires parts without holes." : ""));
                var counts=pvc.ToArray();
                var points=pxy.ToArray();
                var qty=pqty.ToArray();
                var parts=StripPacking.Read(counts,points,qty,!strip);
                var stock = StripPacking.Read(svc.ToArray(), sxy.ToArray(), null);
                // A tilted rectangle can fail the fill test in its input frame.
                // Check the permitted alignments before rejecting Strip Packing.
                if (strip && parts==null && stock!=null && stock.Length>0)
                    foreach (var candidate in StripPacking.Orientations(counts,points,rotations,
                        stock[0],SvgNest.Config.sheetSpacing,TryAllRotations!=0,()=>StopRequested))
                    {
                        parts=StripPacking.Read(counts,candidate.points,qty);
                        if (parts!=null) break;
                    }
                if (parts == null || stock == null || stock.Length == 0 ||
                    Array.Exists(stock, b => Math.Abs(b.W-stock[0].W)>1e-8 || Math.Abs(b.H-stock[0].H)>1e-8))
                    throw new PackingMethodException(name + " requires identical rectangular sheets and " +
                        (strip ? "near-rectangular parts." : "valid part outlines."));
                PackingProgress = name + " | Packing";
                var layout=StripPacking.SolveOriented((int)choice,counts,points,qty,
                    rotations,stock,SvgNest.Config.spacing,SvgNest.Config.sheetSpacing,
                    PartOrder!=null,TryAllRotations!=0,()=>StopRequested);
                if (layout == null || layout.X.Length != N)
                    throw new PackingMethodException(StopRequested ? "Packing cancelled." :
                        name + " could not place all parts. Try more sheets, automatic order or another packing method.");
                PackingProgress = post ? "Tightening" : "Applying layout";
                Compact(layout);
                applyDllLayout(srcOrder, instancesBySource, sheetOx, sheetOy,
                               layout.X, layout.Y, layout.Angle ?? new double[N], layout.Sheet, layout.Group);
                ManagedPackingName = name;
                CurrentGeneration = 1;
                CurrentFitness = 1 + System.Linq.Enumerable.Max(layout.Sheet);
                return;
            }

            // The native rectangle shortcut treats any count >= 2 as a quarter turn.
            if (PackingEngine == 1 || Tightening == 3 || (!hybrid && Array.Exists(rotations,n=>n!=1 && n!=4)))
            {
                RectangularPacking.RequirePolygonPath(svc,sxy);
                ManagedPackingName = "NFP / " + choice;
            }
            var pr = new NfpParams
            {
                placementType  = (int)SvgNest.Config.placementType,
                rotations      = Math.Max(1, SvgNest.Config.rotations),
                mutationRate   = SvgNest.Config.mutationRate,
                populationSize = Math.Max(1, SvgNest.Config.populationSize),
                seed           = SvgNest.Config.seed,
                curveTolerance = SvgNest.Config.curveTolerance,
                clipperScale   = SvgNest.Config.clipperScale,
                spacing        = SvgNest.Config.spacing,
                sheetSpacing   = SvgNest.Config.sheetSpacing,
                rotationLimit  = SvgNest.Config.rotation_limit,
                useHoles       = UseHoles,
                exploreConcave = SvgNest.Config.exploreConcave ? 1 : 0,
                clipByHull     = SvgNest.Config.clipByHull ? 1 : 0,
                clipByRects    = SvgNest.Config.clipByRects ? 1 : 0,
                simplify       = SvgNest.Config.simplify ? 1 : 0,

                // NESTING ORDER | Select fixed order only when a list is supplied.
                mode           = PartOrder == null ? 1 : NfpNestWrapper.nfp_ordered_mode(),
                generations    = Math.Max(1, max_iterations),
                numSeeds       = 0,
                useParallel    = 1,
                timeBudgetSecs = 0,
                maxSheets      = 0,
                edgeSamples      = -1,
                compactionPasses = Tightening == 3 ? 3 : 0,
                // Above eight the DLL caps its sweep at 45-degree steps.
                // Use the on-grid first-fit search if that step is forbidden.
                tryAllRotations  = Array.Exists(rotations,n=>n>8 && n%8!=0) ? 0 : TryAllRotations,
                exactNfp         = ExactNfp,
                // Stop early once the best layout has not improved for 30 generations AND all parts
                // are placed: makes solve time the real convergence time instead of always running
                // the full iteration/time budget. Conservative — measured packing-identical (rects &
                // concave) at >=25; for typical iteration counts it is a no-op or a pure speed win.
                stagnationGens   = 30,
                // Exact Minkowski void exclusion is opt-in (0 = fast convex-hull default). Expose as a
                // component toggle when tight packing around non-convex sheet voids is wanted.
                exactVoids       = 0,
                // Explicit counts keep the native GA and fit fallback on the requested grid.
                smartRotations   = 0,
                rotationTiltDeg  = 0
            };

            var tx = new double[N]; var ty = new double[N]; var ang = new double[N];
            var sid = new int[N]; var pidx = new int[N];
            int nSheets = 0; double fitness = 0; int placed = 0;

            NfpNestWrapper.nfp_cancel_reset();

            int[] pvcA = pvc.ToArray(), pqtyA = pqty.ToArray(), protA = rotations, phcA = phc.ToArray(), phvcA = phvc.ToArray();
            double[] pxyA = pxy.ToArray(), phxyA = phxy.ToArray();
            int[] svcA = svc.ToArray(), shcA = shc.ToArray(), shvcA = shvc.ToArray();
            double[] sxyA = sxy.ToArray(), shxyA = shxy.ToArray();

            if (hybrid)
            {
                PackingProgress = "Preparing Hybrid Strip";
                var job = new HybridStripPacking {
                    // Rank sheets by the same original areas as GH Utilization.
                    NetAreas=srcOrder.ConvertAll(g=>opennest_2.NestMetrics.NetArea(
                        geometry.boundary_sorted[g],ring=>{
                            var curve=ring.Item4;
                            if (curve==null || !curve.IsClosed) return double.NaN;
                            using (var props=AreaMassProperties.Compute(curve))
                                return props?.Area ?? double.NaN;
                        })).ToArray(),
                    Counts=pvcA, XY=pxyA, Qty=pqtyA, Rotations=protA,
                    Holes=phcA, HoleSizes=phvcA, HoleXY=phxyA,
                    Sheets=svcA, StockXY=sxyA, Voids=shcA, VoidSizes=shvcA, VoidXY=shxyA,
                    Ordered=PartOrder != null
                };
                // The reduced solve uses different group indices. Publish only the
                // merged result, never a partial native preview with reindexed IDs.
                var task = Task.Run(() => job.Solve(pr, () => StopRequested));
                bool pollNative = true;
                while (!task.IsCompleted)
                {
                    if (StopRequested) NfpNestWrapper.nfp_cancel();
                    string status = job.Progress;
                    if (pollNative && job.NativeRunning)
                    {
                        // Native fitness only describes this NFP subproblem.
                        // Keep it separate from the best complete layout.
                        try
                        {
                            long generation = NfpNestWrapper.nfp_progress();
                            double fitnessNow = NfpNestWrapper.nfp_fitness();
                            if (generation > 0 && job.NativeRunning)
                            {
                                status += $" | gen {generation}/{pr.generations}";
                                if (fitnessNow > 0 && fitnessNow < double.MaxValue)
                                    status += $" fit {fitnessNow:F3}";
                            }
                        }
                        catch (EntryPointNotFoundException) { pollNative = false; }
                    }
                    PackingProgress = status;
                    Thread.Sleep(40);
                }
                StripPacking.Layout layout;
                try { layout = task.GetAwaiter().GetResult(); }
                catch (Exception ex) { throw new PackingMethodException("Hybrid Strip Packing failed. " + ex.Message); }
                if (layout == null || layout.X.Length != N)
                    throw new PackingMethodException(StopRequested ? "Packing cancelled." :
                        "Hybrid Strip Packing could not fit all parts. Check the stock, offsets and allowed rotations.");
                PackingProgress = post ? "Tightening" : "Applying layout";
                Compact(layout);
                applyDllLayout(srcOrder, instancesBySource, sheetOx, sheetOy,
                               layout.X, layout.Y, layout.Angle ?? new double[N], layout.Sheet, layout.Group);
                ManagedPackingName = "Hybrid Strip Packing / " + job.Strategy;
                CurrentGeneration = 1;
                CurrentFitness = System.Linq.Enumerable.Count(System.Linq.Enumerable.Distinct(layout.Sheet));
                return;
            }

            PackingProgress = null;
            var solveTask = Task.Run(() =>
            {
                // OPENNEST PACKING | Keep the legacy entry point for original strategies.
                if (pr.placementType >= 3)
                {
                    bool target = GravityPoint.IsValid;
                    placed = NfpNestWrapper.nfp_nest_at(
                        G, pvcA, pxyA, pqtyA, protA, phcA, phvcA, phxyA,
                        S, svcA, sxyA, shcA, shvcA, shxyA,
                        ref pr, tx, ty, ang, sid, pidx, out nSheets, out fitness,
                        target ? 1 : 0, target ? GravityPoint.X - sheetOx[0] : 0,
                        target ? GravityPoint.Y - sheetOy[0] : 0);
                    return;
                }
                placed = NfpNestWrapper.nfp_nest(
                    G, pvcA, pxyA, pqtyA, protA, phcA, phvcA, phxyA,
                    S, svcA, sxyA, shcA, shvcA, shxyA,
                    ref pr, tx, ty, ang, sid, pidx, out nSheets, out fitness);
            });

            // Poll for live preview + cooperative cancel while the native solve runs.
            var ptx = new double[N]; var pty = new double[N]; var pang = new double[N];
            var psid = new int[N]; var ppidx = new int[N];
            bool cancelSent = false;
            while (!solveTask.IsCompleted)
            {
                if (StopRequested && !cancelSent) { NfpNestWrapper.nfp_cancel(); cancelSent = true; }
                try
                {
                    CurrentGeneration = (int)NfpNestWrapper.nfp_progress();
                    CurrentFitness = NfpNestWrapper.nfp_fitness();
                    int pc = NfpNestWrapper.nfp_poll_layout(N, ptx, pty, pang, psid, ppidx, out int pns);
                    if (pc > 0)
                    {
                        applyDllLayout(srcOrder, instancesBySource, sheetOx, sheetOy, ptx, pty, pang, psid, ppidx);
                        _liveBorders = BuildLayoutBorders();
                    }
                }
                catch { }
                Thread.Sleep(80);
            }
            try { solveTask.Wait(); } catch (Exception ex) { RhinoApp.WriteLine(ex.ToString()); }

            // Final layout. Do not change any live preview or failed native result.
            if (placed > 0 && post)
                Compact(new StripPacking.Layout { X=tx, Y=ty, Angle=ang, Sheet=sid, Group=pidx });
            applyDllLayout(srcOrder, instancesBySource, sheetOx, sheetOy, tx, ty, ang, sid, pidx);
            CurrentGeneration = (int)Math.Max(1, max_iterations);
            CurrentFitness = fitness;
        }

        // Write a DLL layout (per-instance tx/ty/angle/sheetId in expansion order) into context.Polygons.
        // Converts the DLL's rotate-about-origin convention to the C# GetTransform (rotate-about-Points[0])
        // convention and re-adds each sheet's world min-corner.
        private void applyDllLayout(
            List<int> srcOrder, Dictionary<int, List<int>> instancesBySource,
            double[] sheetOx, double[] sheetOy,
            double[] tx, double[] ty, double[] ang, int[] sid, int[] pidx)
        {
            for (int i = 0; i < context.Sheets.Count; i++) context.Sheets[i].id = i;
            for (int i = 0; i < context.Polygons.Count; i++)
            {
                context.Polygons[i].id = i;
                context.Polygons[i].sheet = null;
            }

            var counter = new Dictionary<int, int>();
            int lastSheet = -1;
            int N = context.Polygons.Count;
            for (int k = 0; k < N; k++)
            {
                int sPos = pidx[k];
                if (sPos < 0 || sPos >= srcOrder.Count) continue;
                int s = srcOrder[sPos];
                if (!counter.TryGetValue(s, out int occ)) occ = 0;
                var list = instancesBySource[s];
                if (occ >= list.Count) continue;
                int polyIdx = list[occ];
                counter[s] = occ + 1;

                int shid = sid[k];
                var poly = context.Polygons[polyIdx];
                if (shid >= 0 && shid < context.Sheets.Count && poly.Points.Length > 0)
                {
                    double th = ang[k] * Math.PI / 180.0;
                    double c = Math.Cos(th), sn = Math.Sin(th);
                    var p0 = poly.Points[0];
                    double corrX = p0.x * c - p0.y * sn - p0.x;
                    double corrY = p0.x * sn + p0.y * c - p0.y;
                    poly.x = tx[k] + sheetOx[shid] + corrX;
                    poly.y = ty[k] + sheetOy[shid] + corrY;
                    poly.rotation = (float)ang[k];
                    poly.sheet = context.Sheets[shid];
                    lastSheet = Math.Max(lastSheet, shid);
                }
                else
                {
                    poly.x = -1000; poly.y = 0; poly.sheet = null;
                }
            }
            // Output sheets are a prefix. Keep skipped sheets so IDs and areas stay aligned.
            context.SheetsNotUsed = context.Sheets.Count - (lastSheet + 1);
        }
    }
}
