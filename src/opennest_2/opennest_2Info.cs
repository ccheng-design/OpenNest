using System;
using System.Drawing;
using Grasshopper;
using Grasshopper.Kernel;

namespace opennest_2
{
  public class opennest_2Info : GH_AssemblyInfo
  {
    public override string Name => "OpenNest_IA";

    //Return a 24x24 pixel bitmap to represent this GHA library.
    public override Bitmap Icon => Properties.Resources.opennest;

    //Return a short string describing the purpose of this GHA library.
    public override string Description => "OpenNest_IA nesting tools for Grasshopper. Based on OpenNest by Petras Vestartas.";

    public override Guid Id => new Guid("1322e1d4-0485-4289-8754-63864456db40");

    //Return a string identifying you or your company.
    public override string AuthorName => "Clark Cheng";

    //Return a string representing your preferred contact details.
    public override string AuthorContact => "cchengg@clarkcheng.design";

    //Return a string representing the version.  This returns the same version as the assembly.
    public override string AssemblyVersion => GetType().Assembly.GetName().Version.ToString();
  }
}