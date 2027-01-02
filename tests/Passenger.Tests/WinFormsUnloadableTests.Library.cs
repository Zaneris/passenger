namespace Passenger.Tests;

public sealed partial class WinFormsUnloadableTests
{
    /// <summary>The library: a control that wants nothing, then one for each way another reaches for what isn't there.</summary>
    private const string Library = """
        using System;
        using System.Collections;
        using System.ComponentModel;
        using System.Drawing;
        using System.Windows.Forms;
        using System.Windows.Forms.Design;
        using WebControl = System.Web.UI.WebControls.WebControl;

        namespace Web48
        {
            internal static class Web
            {
                // Compiled as it is called, so what it names is missed there.
                public static void Touch() => GC.KeepAlive(new WebControl(System.Web.UI.HtmlTextWriterTag.Div));
            }

            public class Plain : Control
            {
                protected override void OnPaint(PaintEventArgs e) => e.Graphics.FillRectangle(Brushes.SteelBlue, ClientRectangle);
            }

            public class WebBased : WebControl
            {
            }

            public class OnAbsent : Absent48.Gone
            {
            }

            public class FilteringDesigner : ControlDesigner
            {
                protected override void PreFilterProperties(IDictionary properties)
                {
                    base.PreFilterProperties(properties);
                    Web.Touch();
                }
            }

            [Designer(typeof(FilteringDesigner))]
            public class ByFilter : Plain
            {
            }
        }
        """;
}
