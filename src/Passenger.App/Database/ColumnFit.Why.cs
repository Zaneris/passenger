using Passenger.App.Containers;
using Passenger.Core;

namespace Passenger.App.Database;

/// <summary>Why a text doesn't fit a column, in words.</summary>
public sealed partial class ColumnFit
{
    /// <summary>Why a text doesn't fit, its secrets masked; null where it does.</summary>
    public Words? WhyNot(string? text) => Fits(text) ? null
        : Refusals.UnfitValue(Column, takes switch
        {
            ColumnTakes.WholeNumber => "whole",
            ColumnTakes.Number => "number",
            ColumnTakes.TrueOrFalse => "truth",
            ColumnTakes.Date => "date",
            ColumnTakes.DateAndTime => "moment",
            ColumnTakes.Time => "time",
            ColumnTakes.Guid => "guid",
            _ => "bytes",
        }, Type, text!.Length > 0 ? "false" : Nullable ? "true" : "neither", TextCuts.To(ContainerSecrets.InSaid(text), 61));
}
