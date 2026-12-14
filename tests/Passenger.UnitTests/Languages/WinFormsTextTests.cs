using System.IO.Compression;
using System.Text.Json;
using Passenger.Core;
using Passenger.Workspace.WinForms;

namespace Passenger.UnitTests.Languages;

/// <summary>Text measured off Windows as Windows Forms' TextRenderer measures it on Windows, from the facts the designer's
/// stand-ins carry (src/Passenger.FormStandIns/Facts/Text.json.gz).</summary>
public sealed class WinFormsTextTests
{
    [Fact]
    public void Every_carried_sample_measures_as_TextRenderer_measured_it_on_Windows()
    {
        TextFacts facts = Carried();
        List<string> unlike = [];
        foreach (FaceFacts face in facts.Faces)
        {
            foreach (SampleFacts sample in face.Samples)
            {
                (int Unpadded, int Width, int Height) measured = (FormText.Width(facts, face, sample.Text), FormText.Width(facts, face, sample.Text, padded: true), FormText.Height(face));
                if (measured != (sample.Unpadded, sample.Width, sample.Height))
                {
                    unlike.Add($"{face.Face} {face.Pixels}px {face.Style} \"{sample.Text}\": {measured} where Windows measured {(sample.Unpadded, sample.Width, sample.Height)}");
                }
            }
        }
        Assert.True(facts.Faces.Count > 100 && unlike.Count == 0, $"{unlike.Count} samples measure otherwise than on Windows:\n{string.Join('\n', unlike.Take(20))}");
    }

    private static TextFacts Carried()
    {
        using Stream packed = typeof(WinFormsTextTests).Assembly.GetManifestResourceStream("Text.json.gz")!;
        using GZipStream text = new(packed, CompressionMode.Decompress);
        return JsonSerializer.Deserialize(text, FormFactsWire.Text)!;
    }
}
