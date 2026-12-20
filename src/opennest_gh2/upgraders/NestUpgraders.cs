using System;
using Grasshopper2.Doc;        // IUpgradeGh1Component, IDocumentObject
using Grasshopper2.Interop;    // IGH_Component (GH2's interop view of a GH1 component)
using opennest_gh2.components;

namespace opennest_gh2.upgraders
{
    // GH1 -> GH2 upgraders. GH2 scans loaded plugin assemblies for IUpgradeGh1Component; when it opens a GH1
    // .gh/.ghx, a GH1 component whose GUID == Grasshopper1Id is replaced by Upgrade(...). We read the GH1
    // settings off UnderlyingObject and reconnect wires + persistent data via TransferInputs/Outputs.

    public sealed class OpenNestCollisionUpgrader : IUpgradeGh1Component
    {
        public Guid Grasshopper1Id => new Guid("61b7283d-bffb-4895-af1d-6ad28ec6fc97");
        public IDocumentObject Upgrade(IGH_Component component)
        {
            var c = new OpenNestCollisionComponent();
            try
            {
                if (component.UnderlyingObject is opennest_2.component_nest src)
                    foreach (var o in src.Options)
                        foreach (var d in c.Options)
                            if (d.Key == o.Key) { d.SelectedIndex = o.SelectedIndex; d.Value = o.Value; d.TextValue = o.TextValue; }
            }
            catch { }
            // GH1 inputs map 1:1 (the GH1 component's own Read fixup always presents the 5-input layout
            // Sheets/Geometry/Iterations/Options/Run, matching GH2); 7 outputs 1:1. Safe() tolerates older
            // in-memory layouts where the trailing inputs don't exist.
            Safe(() => component.TransferInputs(c, new[] { (0, 0), (1, 1), (2, 2), (3, 3), (4, 4) }));
            Safe(() => component.TransferOutputs(c, new[] { (0, 0), (1, 1), (2, 2), (3, 3), (4, 4), (5, 5), (6, 6) }));
            Safe(() => component.TransferInstanceId(c));
            return c;
        }
        static void Safe(Action a) { try { a(); } catch { } }
    }

    public sealed class OpenNest2Upgrader : IUpgradeGh1Component
    {
        public Guid Grasshopper1Id => new Guid("961234a4-a678-4bc0-8ef2-a0f29241748c");
        public IDocumentObject Upgrade(IGH_Component component)
        {
            var c = new OpenNest2Component();
            try
            {
                if (component.UnderlyingObject is opennest_2.component2_nest src)
                    foreach (var o in src.Options)
                        foreach (var d in c.Options)
                            if (d.Key == o.Key) { d.SelectedIndex = o.SelectedIndex; d.Value = o.Value; d.TextValue = o.TextValue; }
            }
            catch { }
            // Inputs map 1:1 (see OpenNestCollisionUpgrader: the GH1 Read fixup presents the 5-input layout).
            Safe(() => component.TransferInputs(c, new[] { (0, 0), (1, 1), (2, 2), (3, 3), (4, 4) }));
            Safe(() => component.TransferOutputs(c, new[] { (0, 0), (1, 1), (2, 2), (3, 3), (4, 4), (5, 5), (6, 6) }));
            Safe(() => component.TransferInstanceId(c));
            return c;
        }
        static void Safe(Action a) { try { a(); } catch { } }
    }

    public sealed class SheetsUpgrader : IUpgradeGh1Component
    {
        public Guid Grasshopper1Id => new Guid("e13c8cb1-54bc-4556-913d-18d7ddeb0995");
        public IDocumentObject Upgrade(IGH_Component component)
        {
            var c = new SheetsComponent();
            // GH1 Sheets inputs now map 1:1 to GH2: 0 Polylines,1 Gap,2 Rows,3 Copies,4 Offset.
            Safe(() => component.TransferInputs(c, new[] { (0, 0), (1, 1), (2, 2), (3, 3), (4, 4) }));
            Safe(() => component.TransferOutputs(c, new[] { (0, 0), (1, 1) }));
            Safe(() => component.TransferInstanceId(c));
            return c;
        }
        static void Safe(Action a) { try { a(); } catch { } }
    }

    public sealed class GeometryUpgrader : IUpgradeGh1Component
    {
        public Guid Grasshopper1Id => new Guid("d44a5d5e-9042-400e-9972-bb179c44973c");
        public IDocumentObject Upgrade(IGH_Component component)
        {
            var c = new GeometryComponent();
            // GH1 Geometry inputs now map 1:1 to GH2: 0 Parts,1 Simplify,2 Hull,3 Copies,4 Offset,5 Attributes.
            Safe(() => component.TransferInputs(c, new[] { (0, 0), (1, 1), (2, 2), (3, 3), (4, 4), (5, 5) }));
            Safe(() => component.TransferOutputs(c, new[] { (0, 0), (1, 1) }));
            Safe(() => component.TransferInstanceId(c));
            return c;
        }
        static void Safe(Action a) { try { a(); } catch { } }
    }
}
