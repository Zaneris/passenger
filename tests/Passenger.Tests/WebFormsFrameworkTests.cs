using Passenger.Core;
using Passenger.Packages;
using Passenger.Tests.Debugging.Helpers;
using Passenger.Xaml.Metadata;
using Passenger.Xaml.Pages;

namespace Passenger.Tests;

/// <summary>A page that uses most of .NET Framework's own controls, each as it is meant to be used, read against its real reference
/// assemblies: nothing in it is marked, as all of it is right. The guard of the rule that a page is never told a wrong that isn't one.</summary>
public sealed class WebFormsFrameworkTests
{
    private const string Page = """"
        <%@ Page Language="C#" MasterPageFile="~/Site.master" AutoEventWireup="true" CodeBehind="clean.aspx.cs" Inherits="Shop.Clean" MyOwnProperty="5" %>
        <%@ Register Assembly="System.Web.DataVisualization, Version=4.0.0.0, Culture=neutral, PublicKeyToken=31bf3856ad364e35" Namespace="System.Web.UI.DataVisualization.Charting" TagPrefix="asp" %>
        <%@ Register Assembly="AjaxControlToolkit" Namespace="AjaxControlToolkit" TagPrefix="ajax" %>
        <%@ Register TagPrefix="mine" Namespace="Shop.Controls" %>
        <%@ MasterType VirtualPath="~/Site.master" %>
        <asp:Content ID="c1" ContentPlaceHolderID="Main" runat="server">
          <asp:ScriptManager ID="sm" runat="server" EnablePartialRendering="true"><Services><asp:ServiceReference Path="~/a.svc" /></Services><Scripts><asp:ScriptReference Name="jquery" /></Scripts></asp:ScriptManager>
          <asp:SqlDataSource ID="s" runat="server" ConnectionString="<%$ ConnectionStrings:Main %>" SelectCommand="select 1" SelectCommandType="StoredProcedure">
            <SelectParameters><asp:ControlParameter ControlID="d" Name="a" PropertyName="SelectedValue" Type="Int32" DefaultValue="1" /><asp:QueryStringParameter Name="q" QueryStringField="q" /><asp:Parameter Name="p" Direction="Output" Size="4" /></SelectParameters>
            <UpdateParameters><asp:SessionParameter Name="z" SessionField="z" ConvertEmptyStringToNull="false" /></UpdateParameters>
          </asp:SqlDataSource>
          <asp:ObjectDataSource ID="o" runat="server" TypeName="Shop.Orders" SelectMethod="All" OldValuesParameterFormatString="{0}" />
          <asp:GridView ID="g" runat="server" AutoGenerateColumns="False" DataSourceID="s" DataKeyNames="Id,Name" AllowPaging="true" PageSize="20" CellPadding="4" GridLines="None" OnRowCommand="g_RowCommand" EmptyDataText="none" ShowHeaderWhenEmpty="true" Width="100%" ForeColor="#333333" BorderWidth="1px">
            <AlternatingRowStyle BackColor="White" ForeColor="#284775" />
            <Columns>
              <asp:CommandField ShowEditButton="True" ButtonType="Image" EditImageUrl="~/e.png" />
              <asp:BoundField DataField="Price" DataFormatString="{0:C}" HtmlEncode="false" ItemStyle-HorizontalAlign="Right" SortExpression="Price" HeaderText="Price" ><ItemStyle Width="80px" /></asp:BoundField>
              <asp:TemplateField HeaderText="x"><ItemTemplate><asp:Label ID="l" runat="server" Text='<%# Bind("Name") %>' Visible='<%# (bool)Eval("On") %>'></asp:Label></ItemTemplate><EditItemTemplate><asp:TextBox runat="server" ID="t" TextMode="MultiLine" Rows="3" MaxLength="50" /></EditItemTemplate></asp:TemplateField>
              <asp:HyperLinkField DataNavigateUrlFields="Id" DataNavigateUrlFormatString="a.aspx?id={0}" Text="go" />
            </Columns>
            <PagerSettings Mode="NumericFirstLast" /><PagerStyle CssClass="p" HorizontalAlign="Center" Font-Size="Small" Font-Bold="true" />
            <SortedAscendingCellStyle BackColor="#E9E7E2" />
          </asp:GridView>
          <asp:DetailsView ID="dv" runat="server" DefaultMode="Insert"><Fields><asp:BoundField DataField="a" /></Fields><FieldHeaderStyle Font-Bold="true" /></asp:DetailsView>
          <asp:ListView ID="lv" runat="server" ItemPlaceholderID="ph" GroupItemCount="3"><LayoutTemplate><ul><asp:PlaceHolder ID="ph" runat="server" /></ul><asp:DataPager runat="server" PageSize="5"><Fields><asp:NumericPagerField ButtonCount="5" /></Fields></asp:DataPager></LayoutTemplate><ItemTemplate><li><%# Eval("a") %></li></ItemTemplate><EmptyDataTemplate>None</EmptyDataTemplate></asp:ListView>
          <asp:Repeater ID="r" runat="server" OnItemDataBound="r_Bound"><HeaderTemplate><table></HeaderTemplate><ItemTemplate><tr><td><%# Container.ItemIndex %></td></tr></ItemTemplate><SeparatorTemplate><hr /></SeparatorTemplate><FooterTemplate></table></FooterTemplate></asp:Repeater>
          <asp:DropDownList ID="d" runat="server" AutoPostBack="True" AppendDataBoundItems="true"><asp:ListItem Value="" Selected="True" Enabled="false">Any</asp:ListItem><asp:ListItem Text="b" /></asp:DropDownList>
          <asp:RadioButtonList runat="server" ID="rb" RepeatDirection="Horizontal" RepeatLayout="Flow" CellSpacing="2"><asp:ListItem>a</asp:ListItem></asp:RadioButtonList>
          <asp:CheckBox ID="cb" runat="server" Checked="true" data-x="1" onclick="go()" InputAttributes-class="x" />
          <asp:Table runat="server" ID="tb" CellPadding="2"><asp:TableHeaderRow TableSection="TableHeader"><asp:TableHeaderCell Scope="Column">h</asp:TableHeaderCell></asp:TableHeaderRow><asp:TableRow><asp:TableCell ColumnSpan="2" VerticalAlign="Top"><b>x</b></asp:TableCell></asp:TableRow></asp:Table>
          <asp:Wizard ID="w" runat="server" ActiveStepIndex="0" DisplaySideBar="false"><WizardSteps><asp:WizardStep ID="w1" runat="server" Title="1" StepType="Start">a</asp:WizardStep><asp:TemplatedWizardStep runat="server"><ContentTemplate>x</ContentTemplate></asp:TemplatedWizardStep></WizardSteps><StepStyle VerticalAlign="Top" /></asp:Wizard>
          <asp:CreateUserWizard runat="server" ID="cw"><WizardSteps><asp:CreateUserWizardStep runat="server"><ContentTemplate>a</ContentTemplate></asp:CreateUserWizardStep><asp:CompleteWizardStep runat="server" /></WizardSteps></asp:CreateUserWizard>
          <asp:Login runat="server" ID="lg" DestinationPageUrl="~/" RememberMeSet="true"><LayoutTemplate><asp:TextBox ID="UserName" runat="server" /></LayoutTemplate><TitleTextStyle BackColor="Red" /></asp:Login>
          <asp:LoginView runat="server" ID="lgv"><AnonymousTemplate>a</AnonymousTemplate><LoggedInTemplate>b</LoggedInTemplate><RoleGroups><asp:RoleGroup Roles="x"><ContentTemplate>c</ContentTemplate></asp:RoleGroup></RoleGroups></asp:LoginView>
          <asp:Menu runat="server" ID="m" Orientation="Horizontal" StaticDisplayLevels="2"><StaticMenuItemStyle HorizontalPadding="5px" /><DynamicHoverStyle BackColor="#fff" /><Items><asp:MenuItem Text="a" NavigateUrl="~/"><asp:MenuItem Text="b" /></asp:MenuItem></Items><LevelMenuItemStyles><asp:MenuItemStyle CssClass="a" /></LevelMenuItemStyles></asp:Menu>
          <asp:TreeView runat="server" ID="tv" ShowCheckBoxes="Leaf,Parent" ExpandDepth="FullyExpand" ImageSet="Arrows"><Nodes><asp:TreeNode Text="a" Expanded="true"><asp:TreeNode Text="b" /></asp:TreeNode></Nodes><DataBindings><asp:TreeNodeBinding DataMember="x" /></DataBindings></asp:TreeView>
          <asp:MultiView runat="server" ID="mv" ActiveViewIndex="0"><asp:View runat="server" ID="v">a<p>x</p></asp:View></asp:MultiView>
          <asp:Calendar runat="server" ID="cal" SelectionMode="DayWeek" FirstDayOfWeek="Monday" DayNameFormat="Shortest" VisibleDate="2020-01-01"><TodayDayStyle BackColor="Red" /></asp:Calendar>
          <asp:ImageMap runat="server" ID="im" HotSpotMode="Navigate"><asp:RectangleHotSpot Top="0" Left="0" Bottom="5" Right="5" NavigateUrl="~/" /></asp:ImageMap>
          <asp:UpdatePanel ID="up" runat="server" UpdateMode="Conditional" ChildrenAsTriggers="false"><Triggers><asp:AsyncPostBackTrigger ControlID="d" EventName="SelectedIndexChanged" /></Triggers><ContentTemplate><div>a</div></ContentTemplate></asp:UpdatePanel>
          <asp:UpdateProgress runat="server" AssociatedUpdatePanelID="up"><ProgressTemplate>...</ProgressTemplate></asp:UpdateProgress>
          <asp:Timer runat="server" ID="ti" Interval="1000" OnTick="ti_Tick" />
          <asp:RangeValidator runat="server" ID="rv" ControlToValidate="d" Type="Integer" MinimumValue="1" MaximumValue="9" ErrorMessage="x" Display="Dynamic" SetFocusOnError="true" ForeColor="Red" />
          <asp:CustomValidator runat="server" OnServerValidate="x" ClientValidationFunction="y" /><asp:ValidationSummary runat="server" ShowMessageBox="True" DisplayMode="BulletList" />
          <asp:Panel runat="server" DefaultButton="b" ScrollBars="Auto" GroupingText="x" Height="20px"><p>x</p><asp:Button ID="b" runat="server" Text="x" OnClick="b_Click" OnClientClick="return true" CommandArgument='<%# Eval("a") %>' /></asp:Panel>
          <asp:Literal runat="server" ID="li" Mode="PassThrough">a <b>x</b></asp:Literal><asp:Localize runat="server" ID="lo">x</asp:Localize><asp:HyperLink runat="server" NavigateUrl="~/a" Target="_blank"><img src="a" /></asp:HyperLink><asp:LinkButton runat="server"><span>a</span></asp:LinkButton>
          <asp:FormView runat="server" ID="fv" ItemType="Shop.Order" SelectMethod="Get" RenderOuterTable="false"><ItemTemplate><%#: Item.Name %></ItemTemplate></asp:FormView>
          <asp:Chart ID="ch" runat="server" Width="400px" Palette="BrightPastel"><Series><asp:Series Name="s" ChartType="Column" XValueMember="a" BorderWidth="2" Color="Red" /></Series><ChartAreas><asp:ChartArea Name="ca" BackColor="White"><AxisX Title="x" IsMarginVisible="false"><MajorGrid Enabled="false" /></AxisX></asp:ChartArea></ChartAreas><Legends><asp:Legend Docking="Bottom" /></Legends></asp:Chart>
          <asp:SiteMapPath runat="server" PathSeparator=" > "><NodeStyle Font-Bold="True" /><CurrentNodeTemplate>a</CurrentNodeTemplate></asp:SiteMapPath><asp:SiteMapDataSource runat="server" ShowStartingNode="false" />
          <asp:XmlDataSource runat="server" DataFile="~/a.xml"><Data><a x="1"/></Data></asp:XmlDataSource><asp:Xml runat="server" DocumentSource="a.xml" /><asp:FileUpload runat="server" AllowMultiple="true" /><asp:HiddenField runat="server" Value="1" /><asp:BulletedList runat="server" BulletStyle="Square"><asp:ListItem>a</asp:ListItem></asp:BulletedList>
          <asp:WebPartManager runat="server" ID="wpm" /><asp:WebPartZone runat="server" ID="z" HeaderText="z"><ZoneTemplate><asp:Label runat="server" Text="x" /></ZoneTemplate><CloseVerb Enabled="False" /></asp:WebPartZone>
          <asp:LinqDataSource runat="server" ID="lq" ContextTypeName="X" TableName="t" EnableUpdate="true"><WhereParameters><asp:Parameter Name="a" Type="String" /></WhereParameters></asp:LinqDataSource><asp:QueryExtender runat="server" TargetControlID="lq"><asp:SearchExpression SearchType="Contains" DataFields="a"><asp:ControlParameter ControlID="d" /></asp:SearchExpression></asp:QueryExtender>
          <ajax:CalendarExtender runat="server" TargetControlID="d" Anything="1" /><mine:Thing runat="server" Any="x"><Inner><b /></Inner></mine:Thing>
          <asp:TextBox runat="server" ID="tx" TextMode="Date" Columns="20" ReadOnly="true" TabIndex="2" Enabled="<%# On %>" placeholder="x" required="required" meta:resourcekey="tx" />
          <svg:g><svg:rect /></svg:g><input type="text" runat="server" id="i" /><select runat="server" id="se"><option>a</option></select><form runat="server"></form>
        </asp:Content>
        """";

    /// <summary>The controls here that .NET Framework doesn't have, whose types a page's project would.</summary>
    private static readonly string[] Others = ["ajax:CalendarExtender", "mine:Thing"];

    /// <summary>The folder of .NET Framework 4.8's reference assemblies, as the tests' own graph restored them.</summary>
    internal static string ReferenceAssemblies()
    {
        string package = Path.Combine(NuGetSettings.PackageCache(Path.GetTempPath()), "microsoft.netframework.referenceassemblies.net48");
        Assert.True(Directory.Exists(package), $"{package}, which tests/UnitTestGraphs/NetFramework restores, isn't there to read a page against");
        return Path.Combine(Directory.EnumerateDirectories(package).First(), "build", FrameworkNames.NetFramework, "v4.8");
    }

    /// <summary>The controls a page may use of .NET Framework 4.8 alone.</summary>
    private static PageControls Controls(PageFile page)
    {
        AssemblyTypes[] assemblies = [.. Directory.EnumerateFiles(ReferenceAssemblies(), "*.dll").Select(AssemblyTypes.Get).OfType<AssemblyTypes>()];
        string root = Path.Combine(Path.GetTempPath(), "no-such-site"), path = Path.Combine(root, "Page.aspx");
        PageConfig config = PageConfig.Of(path, root, _ => null);
        return new PageControls(new TypeSystem(assemblies, [], "Shop"), config.With(page, path, root), _ => null, config.Whole, new HashSet<string>(assemblies.Select(a => a.Name), StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>A site with no project file is brought the reference assemblies a classic project's build takes.</summary>
    [Fact]
    public void The_reference_assemblies_a_site_is_brought_are_a_classic_projects()
    {
        string targets = File.ReadAllText(Path.Combine(Debuggees.Root, "src", "Passenger.NetFramework", "build", "Passenger.NetFramework.targets"));
        Assert.Contains($">{NetFrameworkBuilds.ReferencesVersion}</PassengerReferencesVersion>", targets, StringComparison.Ordinal);
        Assert.Contains($">{NetFrameworkBuilds.ReferencesPackage}$(PassengerReferencesFor)<", targets, StringComparison.Ordinal);
    }

    [Fact]
    public void Nothing_in_a_page_of_the_frameworks_own_controls_used_rightly_is_marked()
    {
        PageFile page = PageFile.Read(Page);
        PageControls controls = Controls(page);
        // A control whose type weren't known would say nothing here.
        Assert.All(page.Tags.Where(t => t.Prefix is not (null or "svg") && !Others.Contains(t.Name)), tag => Assert.True(controls.Of(tag)?.Type is not null, $"{tag.Name} is not known"));
        Assert.Empty(PageDiagnostics.Of(page, controls).Select(p => $"{Page.Substring(p.Range.Start, p.Range.Length)}: {p.Message.English}"));
    }

    /// <summary>What stands in a grid's column or a LoginView's group, which are no controls, is its properties as ASP.NET reads it: their
    /// templates' controls are no fields of the page, their code has the template's Container, and completion offers them.</summary>
    [Fact]
    public void A_columns_and_a_groups_templates_are_templates()
    {
        const string Templated = """
            <%@ Page Language="C#" Inherits="System.Web.UI.Page" %>
            <form id="main" runat="server">
              <asp:GridView ID="Rows" runat="server"><Columns><asp:BoundField DataField="a" /><asp:TemplateField HeaderText="b">
                <ItemTemplate><asp:Label ID="Page_Load" runat="server" Text='<%# Container.DataItemIndex + 1 %>' /></ItemTemplate><EditItemTemplate><asp:TextBox ID="Edited" runat="server" /></EditItemTemplate></asp:TemplateField></Columns></asp:GridView>
              <asp:DataGrid ID="Old" runat="server"><Columns><asp:TemplateColumn><ItemTemplate><asp:Label ID="Each" runat="server" /><%# Container.ItemIndex %></ItemTemplate></asp:TemplateColumn></Columns></asp:DataGrid>
              <asp:LoginView ID="Who" runat="server"><RoleGroups><asp:RoleGroup Roles="a"><ContentTemplate><asp:Button ID="Boss" runat="server" /></ContentTemplate></asp:RoleGroup></RoleGroups></asp:LoginView>
              <asp:Label ID="Edited" runat="server" />
            </form>
            """;
        PageFile page = PageFile.Read(Templated);
        PageControls controls = Controls(page);
        Assert.Equal([("main", "HtmlForm"), ("Rows", "GridView"), ("Old", "DataGrid"), ("Who", "LoginView"), ("Edited", "Label")],
            PageDesigner.FieldsOf(page, controls)!.Select(f => (f.Name, f.Type[(f.Type.LastIndexOf('.') + 1)..])));
        Assert.Empty(PageDiagnostics.Of(page, controls).Select(p => $"{Templated.Substring(p.Range.Start, p.Range.Length)}: {p.Message.English}"));
        string[] opened = [.. PageScript.Of(page, controls, [])!.Pieces.Select(p => p.Before.Trim().Split('\n')[0])];
        // As .NET Framework's own assembly says, which a library's control is read from too.
        Assert.True(opened is [var row, var old] && row.Contains("(global::System.Web.UI.IDataItemContainer Container, ", StringComparison.Ordinal)
            && old.Contains("(global::System.Web.UI.WebControls.DataGridItem Container, ", StringComparison.Ordinal), $"The two templates' code isn't given the Container they are made in: {string.Join("; ", opened)}");

        foreach ((string inside, string template) in ((string, string)[])[("<asp:GridView runat=\"server\"><Columns><asp:TemplateField><", "ItemTemplate"), ("<asp:DataGrid runat=\"server\"><Columns><asp:TemplateColumn><", "EditItemTemplate"),
            ("<asp:LoginView runat=\"server\"><RoleGroups><asp:RoleGroup><", "ContentTemplate")])
        {
            PageFile typed = PageFile.Read(inside);
            string[] offered = [.. PageItems.At(typed, inside.Length, Controls(typed), _ => [])!.Items.Select(i => i.Label)];
            Assert.True(offered.Contains(template) && !offered.Contains("asp:Button"), $"After {inside} completion offers {string.Join(", ", offered.Take(20))}");
        }
    }

    /// <summary>A designer file Visual Studio wrote, its members taken out and written again from its page, is the file it was, byte for byte,
    /// and is left alone as it is: one of each language (THIRD_PARTY_NOTICES.md says whose).</summary>
    [Theory]
    [InlineData("Login.aspx", "cs", "FormsAuth.Login", null)]
    [InlineData("404.aspx", "vb", "GECO.Http404Page", "GECO.MainLayout")]
    public void A_designer_file_is_written_as_visual_studio_wrote_it(string name, string language, string className, string? master)
    {
        string files = Path.Combine(Debuggees.Root, "tests", "Passenger.Tests", "Designers");
        string theirs = File.ReadAllText(Path.Combine(files, $"{name}.designer.{language}.txt"));
        PageFile page = PageFile.Read(File.ReadAllText(Path.Combine(files, name + ".txt")));
        PageDesigner.Members members = PageDesigner.MembersOf(page, Controls(page), _ => master)!;
        Assert.NotEmpty(members.Fields);
        string emptied = Written(theirs, new PageDesigner.Members([], []));
        Assert.DoesNotContain(members.Fields[0].Name, emptied, StringComparison.Ordinal);
        Assert.Equal(theirs, Written(emptied, members));
        Assert.Same(theirs, Written(theirs, members));

        string Written(string text, PageDesigner.Members held) => PageDesigner.Written(text, className, held, _ => false, basic: language == "vb")!;
    }
}
