using Grasshopper.Kernel;
using Grasshopper.Kernel.Data;
using Grasshopper.Kernel.Types;
using Rhino.Geometry;
using System;
using System.Collections.Generic;
using System.Drawing;

namespace opennest_2
{
    public class component_sheets_merge : GH_Component, IGH_VariableParameterComponent
    {

        public override GH_Exposure Exposure
        {
        get { return GH_Exposure.tertiary; }
        }


        public component_sheets_merge()
          : base("Merge Sheets_IA", "Merge Sheets_IA",
            "Combines sheet types and their copies into one stock pool.",
             "OpenNest_IA", "Inputs")
        {
        }



        protected override void RegisterInputParams(GH_Component.GH_InputParamManager pManager)
        {

            pManager.AddGenericParameter("Sheets", "S", "OpenNest Sheets.", GH_ParamAccess.list);
            pManager.AddGenericParameter("Sheets", "S", "OpenNest Sheets.", GH_ParamAccess.list);

        }

        protected override void RegisterOutputParams(GH_Component.GH_OutputParamManager pManager)
        {
            pManager.AddGenericParameter("Sheets", "S", "Merged Sheets.", GH_ParamAccess.item);
        }


        protected override void SolveInstance(IGH_DataAccess DA)
        {

            

            List<nest_rhino_lib.nest_sheets> nest_geo_list = new List<nest_rhino_lib.nest_sheets>();

            for (int i = 0; i< this.Params.Input.Count; i++)
            {

                List<nest_rhino_lib.nest_sheets> nest_geo_list_temp = new List<nest_rhino_lib.nest_sheets>();
                DA.GetDataList(i, nest_geo_list_temp);
                foreach (var geo in nest_geo_list_temp)
                {
                    if (geo != null)
                        nest_geo_list.Add(geo);
                }

            }

            DA.SetData(0, component_nest.CombineSheets(nest_geo_list));
        }

        protected override System.Drawing.Bitmap Icon => Properties.Resources.merge;

        public override Guid ComponentGuid => new Guid("d48d6561-652e-49bd-95e1-08a32569d372");

        //////////////////////////////////////////////////////////////////////////////////////////ZoomableComponent

        bool IGH_VariableParameterComponent.CanInsertParameter(GH_ParameterSide side, int index)
        {
            //We only let input parameters to be added (output number is fixed at one)
            if (side == GH_ParameterSide.Input)
            {
                return true;
            }
            else
            {
                return false;
            }
        }

        bool IGH_VariableParameterComponent.CanRemoveParameter(GH_ParameterSide side, int index)
        {
            //We can only remove from the input
            if (side == GH_ParameterSide.Input && Params.Input.Count > 0)
            {
                return true;
            }
            else
            {
                return false;
            }
        }

        IGH_Param IGH_VariableParameterComponent.CreateParameter(GH_ParameterSide side, int index)
        {
            IGH_Param param = new Grasshopper.Kernel.Parameters.Param_GenericObject();
            param.Access = GH_ParamAccess.list;
            param.Optional = true;
            param.Name = "S";
            param.NickName = "S";
            param.Description = "Sheets" + (Params.Input.Count + 1);

            return param;
        }

        bool IGH_VariableParameterComponent.DestroyParameter(GH_ParameterSide side, int index)
        {
            //Nothing to do here by the moment
            return true;
        }

        void IGH_VariableParameterComponent.VariableParameterMaintenance()
        {
            //Nothing to do here by the moment
        }
    }
}