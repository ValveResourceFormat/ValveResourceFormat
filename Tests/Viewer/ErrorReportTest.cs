using System.Runtime.InteropServices;
using System.Threading.Tasks;
using ValveResourceFormat.App;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.ResourceTypes.ModelAnimation2;

namespace Tests.Viewer
{
    public class ErrorReportTest
    {
        private const string GenericHeading = "An error occurred";

        private readonly TestPlatform Platform = new();

        // Other tests with this key set the port, and no box opens then
        [Test]
        [NotInParallel(nameof(Automation))]
        public async Task BoxHasHeadingTextAndVersion()
        {
            ErrorReport.ShowError(Platform, new InvalidOperationException("The message"), "C:/some/file.vmdl_c");

            await Assert.That(Platform.BoxText!.ReplaceLineEndings("\n"))
                .IsEqualTo($"Source 2 Viewer\n{GenericHeading}\n\nThe message\nC:/some/file.vmdl_c\n\nS2V \n[Copy to clipboard] [Close]");
            await Assert.That(Platform.CopiedText).IsNull();
        }

        [Test]
        [NotInParallel(nameof(Automation))]
        public async Task CopiedReportIsACodeBlock()
        {
            var exception = new InvalidOperationException("The message");
            exception.Data[AnimationGraph.ExceptionDataKey] = "the state" + Environment.NewLine;
            Platform.PressedButton = "Copy to clipboard";

            ErrorReport.ShowError(Platform, exception, "C:/some/file.vmdl_c");

            var report = Platform.CopiedText!;
            await Assert.That(report.ReplaceLineEndings()).IsEqualTo(report);
            report = report.ReplaceLineEndings("\n");
            await Assert.That(report).StartsWith("```\nContext: C:/some/file.vmdl_c\n\nSystem.InvalidOperationException: The message\n\nAnimation graph state:\nthe state\n\nS2V ");
            await Assert.That(report).EndsWith(")\n```\n");

            ErrorReport.ShowError(Platform, new InvalidOperationException("Another"));
            await Assert.That(Platform.CopiedText!.ReplaceLineEndings("\n")).StartsWith("```\nSystem.InvalidOperationException: Another\n\nS2V ");
        }

        [Test]
        [NotInParallel(nameof(Automation))]
        public async Task ReportHasTheWholeVersionAndTheBoxAShortOne()
        {
            var productVersion = typeof(Program).GetProperty(nameof(Program.ProductVersion))!;
            var displayVersion = typeof(Program).GetProperty(nameof(Program.DisplayVersion))!;
            Platform.PressedButton = "Copy to clipboard";

            try
            {
                productVersion.SetValue(null, "21.2.7125+549c8410691e3cc44a6cd6258bbba7170b1e25bf");
                displayVersion.SetValue(null, "21.2.7125 549c84106");
                ErrorReport.ShowError(Platform, new InvalidOperationException("The message"));
            }
            finally
            {
                productVersion.SetValue(null, string.Empty);
                displayVersion.SetValue(null, string.Empty);
            }

            // The graphics card is only known when another test has already used OpenGL
            var graphicsCard = GLEnvironment.GpuRendererAndDriver is { } name ? $" ({name})" : string.Empty;
            var system = $"{RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})";
            await Assert.That(Platform.CopiedText!.ReplaceLineEndings("\n"))
                .EndsWith($"\n\nS2V 21.2.7125 549c8410691e3cc44a6cd6258bbba7170b1e25bf on {system}{graphicsCard}\n```\n");
            await Assert.That(Platform.BoxText!.ReplaceLineEndings("\n")).EndsWith("\n\nS2V 21.2.7125 549c84106\n[Copy to clipboard] [Close]");
        }

#if DEBUG
        [Test]
        [NotInParallel(nameof(Automation))]
        public async Task AutomationGetsTheErrorInsteadOfABox()
        {
            var countBefore = ReportedErrors.Count;
            string[] args = ["--mcp"];

            try
            {
                Automation.TakeSwitch(ref args);
                ErrorReport.ShowError(Platform, new InvalidOperationException("The message"));
                var report = ReportedErrors.Latest!.ReplaceLineEndings("\n");
                ErrorReport.ShowError(Platform, new InvalidOperationException(new string('x', 5000)));

                await Assert.That(report).StartsWith($"{GenericHeading}: The message\n```\nSystem.InvalidOperationException: The message\n");
            }
            finally
            {
                typeof(Automation).GetProperty(nameof(Automation.Port))!.SetValue(null, null);
            }

            await Assert.That(Platform.BoxText).IsNull();
            await Assert.That(ReportedErrors.Count - countBefore).IsEqualTo(2);
            await Assert.That(ReportedErrors.Latest).IsEqualTo($"{GenericHeading}: {new string('x', 3000 - GenericHeading.Length - 2)} ...");
        }
#endif
    }
}
