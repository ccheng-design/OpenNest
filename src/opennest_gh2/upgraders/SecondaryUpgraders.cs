using System;
using Grasshopper2.Doc;
using Grasshopper2.Interop;
using opennest_gh2.components;

namespace opennest_gh2.upgraders
{
    // GH1 -> GH2 upgraders for the secondary / utility components (Up.Safe lives in MoreUpgraders.cs).

    public sealed class PcaUpgrader : IUpgradeGh1Component
    {
        public Guid Grasshopper1Id => new Guid("40087806-27af-4512-b89e-6a41e5f77da2");
        public IDocumentObject Upgrade(IGH_Component c)
        {
            var g = new PcaComponent();
            Up.Safe(() => c.TransferInputs(g, new[] { (0, 0) }));
            Up.Safe(() => c.TransferOutputs(g, new[] { (0, 0), (1, 1), (2, 2) }));
            Up.Safe(() => c.TransferInstanceId(g));
            return g;
        }
    }

    public sealed class InscribeCircleUpgrader : IUpgradeGh1Component
    {
        public Guid Grasshopper1Id => new Guid("7da584fe-da13-4ec3-8657-aba92c6f54da");
        public IDocumentObject Upgrade(IGH_Component c)
        {
            var g = new InscribeCircleComponent();
            Up.Safe(() => c.TransferInputs(g, new[] { (0, 0), (1, 1) }));
            Up.Safe(() => c.TransferOutputs(g, new[] { (0, 0) }));
            Up.Safe(() => c.TransferInstanceId(g));
            return g;
        }
    }

    public sealed class RegionSlitsUpgrader : IUpgradeGh1Component
    {
        public Guid Grasshopper1Id => new Guid("d767b85d-4107-41b5-8d67-1a84fe470771");
        public IDocumentObject Upgrade(IGH_Component c)
        {
            var g = new RegionSlitsComponent();
            Up.Safe(() => c.TransferInputs(g, new[] { (0, 0), (1, 1), (2, 2) }));
            Up.Safe(() => c.TransferOutputs(g, new[] { (0, 0) }));   // Topology (1) dropped
            Up.Safe(() => c.TransferInstanceId(g));
            return g;
        }
    }

    public sealed class TextUpgrader : IUpgradeGh1Component
    {
        public Guid Grasshopper1Id => new Guid("4a968443-2933-4150-9eee-2dc238d1bea9");
        public IDocumentObject Upgrade(IGH_Component c)
        {
            var g = new TextComponent();
            Up.Safe(() => c.TransferInputs(g, new[] { (0, 0), (1, 1), (2, 2), (3, 3) }));
            Up.Safe(() => c.TransferOutputs(g, new[] { (0, 0) }));
            Up.Safe(() => c.TransferInstanceId(g));
            return g;
        }
    }

    public sealed class TransformGuidUpgrader : IUpgradeGh1Component
    {
        public Guid Grasshopper1Id => new Guid("c154d421-f4dc-43c2-ae49-94a36e61d78e");
        public IDocumentObject Upgrade(IGH_Component c)
        {
            var g = new TransformGuidComponent();
            Up.Safe(() => c.TransferInputs(g, new[] { (0, 0), (1, 1), (2, 2) }));
            Up.Safe(() => c.TransferInstanceId(g));
            return g;
        }
    }

    public sealed class RhinoObjectsUpgrader : IUpgradeGh1Component
    {
        public Guid Grasshopper1Id => new Guid("037295af-369f-4fe3-ad32-f915686f9e04");
        public IDocumentObject Upgrade(IGH_Component c)
        {
            var g = new RhinoObjectsComponent();
            Up.Safe(() => c.TransferInputs(g, new[] { (0, 0), (1, 1) }));
            Up.Safe(() => c.TransferOutputs(g, new[] { (0, 0), (1, 1) }));
            Up.Safe(() => c.TransferInstanceId(g));
            return g;
        }
    }

    public sealed class UnrollUpgrader : IUpgradeGh1Component
    {
        public Guid Grasshopper1Id => new Guid("8ea71658-f04e-4480-9c36-205a0c1c4971");
        public IDocumentObject Upgrade(IGH_Component c)
        {
            var g = new UnrollComponent();
            // 1:1 with GH1: inputs Mesh/Brep,Curves,Points,Text,Text point; outputs Brep,Curves,Points,TextDotsLocation,TextDots.
            Up.Safe(() => c.TransferInputs(g, new[] { (0, 0), (1, 1), (2, 2), (3, 3), (4, 4) }));
            Up.Safe(() => c.TransferOutputs(g, new[] { (0, 0), (1, 1), (2, 2), (3, 3), (4, 4) }));
            Up.Safe(() => c.TransferInstanceId(g));
            return g;
        }
    }

    public sealed class BinPackingUpgrader : IUpgradeGh1Component
    {
        public Guid Grasshopper1Id => new Guid("7ee011ee-569d-4e8c-86ae-31bd5719e76d");
        public IDocumentObject Upgrade(IGH_Component c)
        {
            var g = new BinPackingComponent();
            Up.Safe(() => c.TransferInputs(g, new[] { (0, 0), (1, 1) }));
            Up.Safe(() => c.TransferOutputs(g, new[] { (0, 0), (1, 1) }));
            Up.Safe(() => c.TransferInstanceId(g));
            return g;
        }
    }

    public sealed class GeometryRhinoUpgrader : IUpgradeGh1Component
    {
        public Guid Grasshopper1Id => new Guid("87276d4c-c858-4846-9f5e-9cfbc77eb48d");
        public IDocumentObject Upgrade(IGH_Component c)
        {
            var g = new GeometryRhinoComponent();
            // Legacy GH1 layout: 0 Layer,1 Copies,2 Simplify,3 Sort,4 Offset,5 Guid. GH2 now inserts
            // Rotations at 5, so the old Guid maps to GH2 index 6 (Rotations 5 keeps its default).
            Up.Safe(() => c.TransferInputs(g, new[] { (0, 0), (1, 1), (2, 2), (3, 3), (4, 4), (5, 6) }));
            Up.Safe(() => c.TransferOutputs(g, new[] { (0, 0), (1, 1), (2, 2), (3, 3), (4, 4) }));
            Up.Safe(() => c.TransferInstanceId(g));
            return g;
        }
    }

    public sealed class SimplifyUpgrader : IUpgradeGh1Component
    {
        public Guid Grasshopper1Id => new Guid("85bad845-a34d-4019-b2a6-fd375511776a");
        public IDocumentObject Upgrade(IGH_Component c)
        {
            var g = new SimplifyComponent();
            Up.Safe(() => c.TransferInputs(g, new[] { (0, 0), (1, 1) }));
            Up.Safe(() => c.TransferOutputs(g, new[] { (0, 0), (1, 1), (2, 2) }));
            Up.Safe(() => c.TransferInstanceId(g));
            return g;
        }
    }

    public sealed class PackUpgrader : IUpgradeGh1Component
    {
        public Guid Grasshopper1Id => new Guid("fb51013c-2ed7-4f56-8580-0f88099dc9b1");
        public IDocumentObject Upgrade(IGH_Component c)
        {
            var g = new PackComponent();
            Up.Safe(() => c.TransferInputs(g, new[] { (0, 0), (1, 1), (2, 2), (3, 3), (4, 4) }));
            Up.Safe(() => c.TransferOutputs(g, new[] { (0, 0), (1, 1) }));
            Up.Safe(() => c.TransferInstanceId(g));
            return g;
        }
    }
}
