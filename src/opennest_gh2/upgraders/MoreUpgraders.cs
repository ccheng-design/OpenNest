using System;
using Grasshopper2.Doc;
using Grasshopper2.Interop;
using opennest_gh2.components;

namespace opennest_gh2.upgraders
{
    internal static class Up { public static void Safe(Action a) { try { a(); } catch { } } }

    public sealed class OpenNest1Upgrader : IUpgradeGh1Component
    {
        public Guid Grasshopper1Id => new Guid("527dee37-caf6-40eb-9abc-c3575b7267ac");
        public IDocumentObject Upgrade(IGH_Component c)
        {
            var g = new OpenNest1Component();
            // GH1: Sheets0 Geo1 Spacing2 Placement3 Tolerance4 Rotations5 Iterations6 Seed7 Tries8 Reset9 Run10
            // GH2: Sheets0 Geo1 Spacing2 Placement3 Tolerance4 Rotations5 Iterations6 Seed7 Run8
            Up.Safe(() => c.TransferInputs(g, new[] { (0, 0), (1, 1), (2, 2), (3, 3), (4, 4), (5, 5), (6, 6), (7, 7), (10, 8) }));
            Up.Safe(() => c.TransferOutputs(g, new[] { (0, 0), (1, 1), (2, 2), (3, 3), (4, 4) }));
            Up.Safe(() => c.TransferInstanceId(g));
            return g;
        }
    }

    public sealed class MergeUpgrader : IUpgradeGh1Component
    {
        public Guid Grasshopper1Id => new Guid("c2806c30-8c37-4bcd-ba56-8cddf3f4c388");
        public IDocumentObject Upgrade(IGH_Component c)
        {
            var g = new MergeComponent();
            Up.Safe(() => c.TransferInputs(g, new[] { (0, 0), (1, 1) }));
            Up.Safe(() => c.TransferOutputs(g, new[] { (0, 0) }));
            Up.Safe(() => c.TransferInstanceId(g));
            return g;
        }
    }

    public sealed class SheetsSurfacesUpgrader : IUpgradeGh1Component
    {
        public Guid Grasshopper1Id => new Guid("cb050725-3ab2-4e9d-9210-13a8e8a256d1");
        public IDocumentObject Upgrade(IGH_Component c)
        {
            var g = new SheetsSurfacesComponent();
            Up.Safe(() => c.TransferInputs(g, new[] { (0, 0), (3, 1), (1, 2), (4, 3) }));
            Up.Safe(() => c.TransferOutputs(g, new[] { (0, 0), (1, 1) }));
            Up.Safe(() => c.TransferInstanceId(g));
            return g;
        }
    }

    public sealed class GeometrySurfacesUpgrader : IUpgradeGh1Component
    {
        public Guid Grasshopper1Id => new Guid("dbe59ec8-7943-40b0-aee7-665393bceb1a");
        public IDocumentObject Upgrade(IGH_Component c)
        {
            var g = new GeometrySurfacesComponent();
            Up.Safe(() => c.TransferInputs(g, new[] { (0, 0), (1, 1), (2, 2), (3, 3), (4, 4) }));   // +Offset
            Up.Safe(() => c.TransferOutputs(g, new[] { (0, 0), (1, 1) }));
            Up.Safe(() => c.TransferInstanceId(g));
            return g;
        }
    }

    public sealed class ProjectUpgrader : IUpgradeGh1Component
    {
        public Guid Grasshopper1Id => new Guid("793e94da-50e4-44c7-a53f-d6ab5a3b1718");
        public IDocumentObject Upgrade(IGH_Component c)
        {
            var g = new ProjectComponent();
            Up.Safe(() => c.TransferInputs(g, new[] { (0, 0) }));
            Up.Safe(() => c.TransferOutputs(g, new[] { (0, 0), (1, 1) }));
            Up.Safe(() => c.TransferInstanceId(g));
            return g;
        }
    }
}
