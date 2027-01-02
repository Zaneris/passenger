namespace Passenger.Tests;

public sealed partial class WinFormsUnloadableTests
{
    /// <summary>The library: a control that wants nothing, then a control, component or form for each way one reaches for what only .NET Framework has, or for another library that isn't there.</summary>
    private const string Library = """
        using System;
        using System.Collections.Generic;
        using System.ComponentModel;
        using System.ComponentModel.Design;
        using System.ComponentModel.Design.Serialization;
        using System.Drawing;
        using System.Drawing.Design;
        using System.Globalization;
        using System.Threading;
        using System.Windows.Forms;
        using System.Windows.Forms.Design;
        using WebControl = System.Web.UI.WebControls.WebControl;

        namespace Web48
        {
            internal static class Web
            {
                // Compiled as it is called, so it fails there.
                public static void Touch() => new Inner().Go();
                private sealed class Inner { public void Go() { object made = new WebControl(System.Web.UI.HtmlTextWriterTag.Div); GC.KeepAlive(made); } }
            }

            public class Plain : Control { protected override void OnPaint(PaintEventArgs e) => e.Graphics.FillRectangle(Brushes.SteelBlue, ClientRectangle); }

            public class InConstructor : Plain { public InConstructor() => Web.Touch(); }
            public class InInitializer : Plain { private static readonly Type Kept = typeof(WebControl); public InInitializer() => GC.KeepAlive(Kept); }
            public class OfField : Plain { private WebControl kept; public WebControl Shown; public bool Is => kept == null; }
            public class OfProperty : Plain { public WebControl Page { get; set; } }
            public class OfList : Plain { public List<WebControl> Pages { get; } = new List<WebControl>(); }
            public class OfGetter : Plain { public string Page { get { Web.Touch(); return "a"; } set { } } }
            public class OfMethod : Plain { public void Show(WebControl page) { } public WebControl Find() => null; public void AddRange(WebControl[] pages) { } }
            public delegate void PageHandler(object sender, WebControl page);
            public class OfEvent : Plain { public event PageHandler Paged; public void Raise() => Paged?.Invoke(this, null); }
            public class InPaint : Plain { protected override void OnPaint(PaintEventArgs e) => Web.Touch(); }
            public class InWindow : Plain { protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Web.Touch(); } }
            public class InProcedure : Plain { protected override void WndProc(ref Message m) { if (m.Msg == 0x18 || m.Msg == 0x0F || m.Msg == 0x05) Web.Touch(); base.WndProc(ref m); } }
            public class InLayout : Plain { protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); Web.Touch(); } }
            public class InResize : Plain { protected override void OnResize(EventArgs e) { base.OnResize(e); if (Width > 90) Web.Touch(); } }
            public class InSite : Plain { public override ISite Site { get => base.Site; set { base.Site = value; if (value != null) Web.Touch(); } } }
            public class InDispose : Plain { protected override void Dispose(bool disposing) { base.Dispose(disposing); if (disposing) Web.Touch(); } }
            public class InTimer : Plain { private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 1 }; public InTimer() { timer.Tick += (_, e) => Web.Touch(); timer.Start(); } }
            public class InPosted : Plain { protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); BeginInvoke(new Action(Web.Touch)); } }
            public class InIdle : Plain { public InIdle() => Application.Idle += (_, e) => Web.Touch(); }
            public class InThread : Plain { public InThread() => new Thread(Web.Touch) { IsBackground = true }.Start(); }
            public class InInit : Plain, ISupportInitialize { public void BeginInit() => Web.Touch(); public void EndInit() => Web.Touch(); }

            public class TouchingDesigner : ControlDesigner { public override void Initialize(IComponent component) { Web.Touch(); base.Initialize(component); } }
            [Designer(typeof(TouchingDesigner))] public class ByDesigner : Plain { }
            public class FilteringDesigner : ControlDesigner { protected override void PreFilterProperties(System.Collections.IDictionary properties) { base.PreFilterProperties(properties); Web.Touch(); } }
            [Designer(typeof(FilteringDesigner))] public class ByFilter : Plain { }
            public class DrawingDesigner : ControlDesigner { protected override void OnPaintAdornments(PaintEventArgs e) => Web.Touch(); }
            [Designer(typeof(DrawingDesigner))] public class ByAdornments : Plain { }
            public class WebDesigner : ControlDesigner, System.Web.UI.IPostBackEventHandler { public void RaisePostBackEvent(string a) { } }
            [Designer(typeof(WebDesigner))] public class ByWebDesigner : Plain { }
            public class NewDesigner : ControlDesigner { public override void InitializeNewComponent(System.Collections.IDictionary values) { base.InitializeNewComponent(values); Web.Touch(); } }
            [Designer(typeof(NewDesigner))] public class ByNewDesigner : Plain { }

            public class TouchingConverter : TypeConverter
            {
                public override bool CanConvertFrom(ITypeDescriptorContext c, Type t) { Web.Touch(); return true; }
                public override bool CanConvertTo(ITypeDescriptorContext c, Type t) { Web.Touch(); return true; }
                public override object ConvertTo(ITypeDescriptorContext c, CultureInfo i, object v, Type t) { Web.Touch(); return "a"; }
                public override object ConvertFrom(ITypeDescriptorContext c, CultureInfo i, object v) { Web.Touch(); return new Skin(); }
            }
            public class MadeConverter : TypeConverter { public MadeConverter() => Web.Touch(); }
            public class WebConverter : TypeConverter, System.Web.UI.IPostBackEventHandler { public void RaisePostBackEvent(string a) { } }
            [TypeConverter(typeof(TouchingConverter))] public class Skin { public int Depth { get; set; } = 3; }
            public class ByConverter : Plain { public Skin Skin { get; set; } = new Skin(); }
            public class ByMadeConverter : Plain { [TypeConverter(typeof(MadeConverter))] public Size Room { get; set; } = new Size(3, 4); }
            public class ByWebConverter : Plain { [TypeConverter(typeof(WebConverter))] public Size Room { get; set; } = new Size(3, 4); }
            public class WebEditor : UITypeEditor, System.Web.UI.IPostBackEventHandler { public void RaisePostBackEvent(string a) { } }
            public class MadeEditor : UITypeEditor { public MadeEditor() => Web.Touch(); }
            public class ByEditor : Plain { [Editor(typeof(WebEditor), typeof(UITypeEditor))] public string Page { get; set; } = "a"; [Editor(typeof(MadeEditor), typeof(UITypeEditor))] public string Other { get; set; } = "b"; }

            public class BySerialize : Plain { public int Depth { get; set; } = 3; public bool ShouldSerializeDepth() { Web.Touch(); return true; } public void ResetDepth() => Web.Touch(); }
            public class TouchingSerializer : CodeDomSerializer { public override object Serialize(IDesignerSerializationManager m, object v) { Web.Touch(); return null; } public override object Deserialize(IDesignerSerializationManager m, object v) { Web.Touch(); return null; } }
            [DesignerSerializer(typeof(TouchingSerializer), typeof(CodeDomSerializer))] public class BySerializer : Plain { }

            [AttributeUsage(AttributeTargets.All)] public class NamesAttribute : Attribute { public NamesAttribute(Type of) => Of = of; public Type Of { get; } }
            [AttributeUsage(AttributeTargets.All)] public class TouchesAttribute : Attribute { public TouchesAttribute() => Web.Touch(); }
            [Names(typeof(WebControl))] public class ByAttribute : Plain { }
            [Touches] public class ByTouchingAttribute : Plain { }
            public class ByPropertyAttribute : Plain { [Names(typeof(WebControl))] public int Depth { get; set; } = 3; }
            public class ByEventAttribute : Plain { [Names(typeof(WebControl))] public event EventHandler Paged; public void Raise() => Paged?.Invoke(this, null); }
            [ToolboxBitmap(typeof(WebControl), "a.bmp")] public class ByPicture : Plain { }
            public class WebItem : ToolboxItem { public WebItem() => Web.Touch(); }
            [ToolboxItem(typeof(WebItem))] public class ByToolboxItem : Plain { }

            // The same where the very method that is called names what is missing, so that it is never entered.
            public class DirectPaint : Plain { protected override void OnPaint(PaintEventArgs e) { WebControl w = new WebControl(System.Web.UI.HtmlTextWriterTag.Div); GC.KeepAlive(w); } }
            public class DirectLayout : Plain { protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); WebControl w = new WebControl(System.Web.UI.HtmlTextWriterTag.Div); GC.KeepAlive(w); } }
            public class DirectProcedure : Plain { protected override void WndProc(ref Message m) { WebControl w = null; GC.KeepAlive(w); if (m.Msg == 0x0F) { w = new WebControl(System.Web.UI.HtmlTextWriterTag.Div); GC.KeepAlive(w); } base.WndProc(ref m); } }
            public class DirectTick : Plain { private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 1 }; public DirectTick() { timer.Tick += Tick; timer.Start(); } private void Tick(object s, EventArgs e) { WebControl w = new WebControl(System.Web.UI.HtmlTextWriterTag.Div); GC.KeepAlive(w); } }
            public class DirectProperties : Plain, ICustomTypeDescriptor
            {
                public AttributeCollection GetAttributes() => TypeDescriptor.GetAttributes(this, true); public string GetClassName() => TypeDescriptor.GetClassName(this, true); public string GetComponentName() => TypeDescriptor.GetComponentName(this, true);
                public TypeConverter GetConverter() => TypeDescriptor.GetConverter(this, true); public EventDescriptor GetDefaultEvent() => TypeDescriptor.GetDefaultEvent(this, true); public PropertyDescriptor GetDefaultProperty() => TypeDescriptor.GetDefaultProperty(this, true);
                public object GetEditor(Type t) => TypeDescriptor.GetEditor(this, t, true); public EventDescriptorCollection GetEvents(Attribute[] a) => TypeDescriptor.GetEvents(this, a, true); public EventDescriptorCollection GetEvents() => TypeDescriptor.GetEvents(this, true);
                public PropertyDescriptorCollection GetProperties(Attribute[] a) { WebControl w = new WebControl(System.Web.UI.HtmlTextWriterTag.Div); GC.KeepAlive(w); return null; } public PropertyDescriptorCollection GetProperties() => GetProperties(null);
                public object GetPropertyOwner(PropertyDescriptor d) => this;
            }
            // A child of its own, which no designer hears fail.
            public class ChildPaint : Plain { public ChildPaint() => Controls.Add(new InPaint { Dock = DockStyle.Fill }); }
            public class ChildProcedure : Plain { public ChildProcedure() => Controls.Add(new InProcedure { Dock = DockStyle.Fill }); }
            public class ChildDirect : Plain { public ChildDirect() => Controls.Add(new DirectProcedure { Dock = DockStyle.Fill }); }
            public class ChildWindow : Plain { public ChildWindow() => Controls.Add(new InWindow { Dock = DockStyle.Fill }); }
            public class ChildThread : Plain { public ChildThread() { Thread t = new Thread(Web.Touch); if (Environment.OSVersion.Platform == PlatformID.Win32NT) { t.SetApartmentState(ApartmentState.STA); } t.IsBackground = true; t.Start(); t.Join(); } }
            // A whole library that isn't there: one of .NET Framework's, and a vendor's own.
            public class OfExtensions : Plain { public OfExtensions() => Go(); private static void Go() => GC.KeepAlive(new System.Web.Script.Serialization.JavaScriptSerializer()); }
            public class OfAbsent : Plain { public OfAbsent() => Go(); private static void Go() => GC.KeepAlive(new Absent48.Gone()); }
            public class OnAbsent : Absent48.Gone { }
            public class ByAbsent : Plain, Absent48.IGone { }
            public class AbsentProperty : Plain { public Absent48.Gone Gone { get; set; } }
            public class TrayOfAbsent : Component { public TrayOfAbsent() => Go(); private static void Go() => GC.KeepAlive(new Absent48.Gone()); }

            [ProvideProperty("Page", typeof(Control))]
            public class DirectProvides : Component, IExtenderProvider { public bool CanExtend(object o) { WebControl w = new WebControl(System.Web.UI.HtmlTextWriterTag.Div); GC.KeepAlive(w); return true; } public string GetPage(Control c) => ""; public void SetPage(Control c, string v) { } }
            // Not loaded at all: what each is made of is missing.
            public class OfInterface : Plain, System.Web.UI.IPostBackEventHandler { public void RaisePostBackEvent(string a) { } }
            public class WebBased : WebControl { }
            public class OnOfInterface : OfInterface { }

            [ProvideProperty("Page", typeof(Control))]
            public class Provides : Component, IExtenderProvider { public bool CanExtend(object o) { Web.Touch(); return true; } public string GetPage(Control c) => ""; public void SetPage(Control c, string v) { } }
            public class InTray : Component { public InTray() => Web.Touch(); }
            public class TrayOfInterface : Component, System.Web.UI.IPostBackEventHandler { public void RaisePostBackEvent(string a) { } }
            public class BaseForm : Form { public BaseForm() => Web.Touch(); }
            public class BaseOfInterface : Form, System.Web.UI.IPostBackEventHandler { public void RaisePostBackEvent(string a) { } }
            public class LoadingForm : Form { protected override void OnLoad(EventArgs e) { base.OnLoad(e); Web.Touch(); } public WebControl Page { get; set; } }
        }
        """;
}
