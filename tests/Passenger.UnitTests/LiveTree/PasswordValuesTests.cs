using Passenger.Inspector;

namespace Passenger.UnitTests.LiveTree;

/// <summary>A password's box as every inspector answers of it: where its framework lists its text as typed among its
/// properties, what goes to Passenger has a dot for each character.</summary>
public sealed class PasswordValuesTests
{
    [Fact]
    public void A_password_boxs_text_goes_as_dots_under_any_name_and_every_other_value_as_it_is() => Cases.Each(
        ((string Name, string Shown, string Given)[])
        [
            ("Text", "\"hunter2\"", "\"•••••••\""), ("Entry.Text", "\"ab\"", "\"••\""), ("Password", "hunter2", "•••••••"), ("SelectedText", "\"n\"", "\"•\""),
            ("Text", "\"••\"", "\"••\""), ("Text", "\"\"", "\"\""), ("Text", ShownValues.None, ShownValues.None), ("Placeholder", "\"Your PIN\"", "\"Your PIN\""), ("TextColor", "#FF0000", "#FF0000"),
        ],
        row => Assert.Equal(row.Given, Words.Guarded(row.Name, row.Shown)));

    [Fact]
    public void An_inspectors_answers_hold_no_password_though_its_framework_lists_it_as_typed()
    {
        object box = new(), other = new();
        Listing inspector = new(box);
        string Text(object element) => inspector.Handle(new Request(1, Wire.Details, inspector.IdOf(element))).Details!.Properties.Single(p => p.Name == "Text").Value;
        Assert.Equal(("\"••••\"", "\"1234\""), (Text(box), Text(other)));
        Assert.Equal(("\"••••\"", "\"1234\""), (inspector.Asked(box)["Text"], inspector.Asked(other)["Text"]));
    }

    /// <summary>An inspector of a framework that lists every box's text as typed; <paramref name="password"/> is a password's.</summary>
    private sealed class Listing(object password) : Inspecting<object>(null!)
    {
        private const string Typed = "\"1234\"";

        public Dictionary<string, string> Asked(object element) => Guarded(element, new Dictionary<string, string> { ["Text"] = Typed })!;

        protected override ElementDetails DetailsOf(object element) => new(IdOf(element), "Box", "App.Box", null, [], [], null, null, null,
            new LayoutInfo(new Box(0, 0, 1, 1), null, 1, 1, new Edges(0, 0, 0, 0), null, null, "Fill", "Fill"),
            [new PropertyValue("Text", "Box", false, "String", Typed, InspectorSays.Source(ValueSources.Local), null, null)], []);

        protected override bool HidesText(object element) => element == password;

        protected override AppTree Tree(Request request) => throw new NotSupportedException();

        protected override List<AppWindow> Windows() => throw new NotSupportedException();

        protected override string? TextOf(object element) => null;

        protected override bool Captioned(object element) => false;

        protected override IEnumerable<object> Held(object element) => [];

        protected override void Pick(bool on) => throw new NotSupportedException();

        protected override void Outline(object? element) => throw new NotSupportedException();

        protected override Picture Capture(object element, Request request) => throw new NotSupportedException();

        protected override InputDone Do(InputAction input) => throw new NotSupportedException();

        protected override void Watch(int breakpoint, object element, string property, string? hitCondition) => throw new NotSupportedException();

        protected override void Unwatch(int breakpoint) => throw new NotSupportedException();

        protected override XamlValues ValuesOf(Request request) => throw new NotSupportedException();

        protected override XamlValues MadeAt(XamlRead read) => throw new NotSupportedException();

        protected override List<AppWindow> SetOverlays(Request request) => throw new NotSupportedException();

        protected override XamlReloaded Reload(XamlChange change) => throw new NotSupportedException();

        protected override bool LeftOut(object element) => false;

        protected override void Later(TimeSpan delay, Action action) => throw new NotSupportedException();

        protected override void Stopping() => throw new NotSupportedException();
    }
}
