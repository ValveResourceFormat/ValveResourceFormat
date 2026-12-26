using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Source2Viewer;
using Source2Viewer.Configuration;
using Source2Viewer.Main;
using Source2Viewer.UI.Base;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.ResourceTypes.ModelAnimation2;
using ValveResourceFormat.Utils;

namespace Tests.Viewer
{
    public class ErrorReportTest
    {
        private const string GenericHeading = "An error occurred";
        private const string NewerFormatHeading = "This file may use a format that this version of S2V does not support";

        private readonly TestPlatform platform = new();

        // Other tests with this key set the port, and no box opens then
        [Test]
        [NotInParallel(nameof(Automation))]
        public async Task BoxHasHeadingTextAndVersion()
        {
            ErrorReport.ShowError(platform, new InvalidOperationException("The message"), "C:/some/file.vmdl_c");

            await Assert.That(platform.BoxText!.ReplaceLineEndings("\n"))
                .IsEqualTo($"Source 2 Viewer\n{GenericHeading}\n\nThe message\nC:/some/file.vmdl_c\n\nS2V \n[Copy to clipboard] [Close]");
            await Assert.That(platform.CopiedText).IsNull();
        }

        [Test]
        [NotInParallel(nameof(Automation))]
        public async Task HeadingFollowsTheOuterException()
        {
            async Task AssertHeading(Exception exception, string heading)
            {
                ErrorReport.ShowError(platform, exception);
                await Assert.That(platform.BoxText).StartsWith($"Source 2 Viewer\n{heading}{Environment.NewLine}");
            }

            await AssertHeading(new UnexpectedMagicException("Unexpected", 1, "magic"), NewerFormatHeading);
            await AssertHeading(new NotImplementedException(), NewerFormatHeading);
            await AssertHeading(new PlatformNotSupportedException(), NewerFormatHeading);
            await AssertHeading(new InvalidOperationException("Outer", new NotSupportedException()), GenericHeading);
        }

        [Test]
        [NotInParallel(nameof(Automation))]
        public async Task CopiedReportIsACodeBlock()
        {
            var exception = new InvalidOperationException("The message");
            exception.Data[AnimationGraph.ExceptionDataKey] = "the state" + Environment.NewLine;
            platform.PressedButton = "Copy to clipboard";

            ErrorReport.ShowError(platform, exception, "C:/some/file.vmdl_c");

            var report = platform.CopiedText!;
            await Assert.That(report.ReplaceLineEndings()).IsEqualTo(report);
            report = report.ReplaceLineEndings("\n");
            await Assert.That(report).StartsWith("```\nContext: C:/some/file.vmdl_c\n\nSystem.InvalidOperationException: The message\n\nAnimation graph state:\nthe state\n\nS2V ");
            await Assert.That(report).EndsWith(")\n```\n");

            ErrorReport.ShowError(platform, new InvalidOperationException("Another"));
            await Assert.That(platform.CopiedText!.ReplaceLineEndings("\n")).StartsWith("```\nSystem.InvalidOperationException: Another\n\nS2V ");
        }

        [Test]
        [NotInParallel(nameof(Automation))]
        public async Task ErrorIsLogged()
        {
            var first = Log.Count;

            ErrorReport.ShowError(platform, new InvalidOperationException("First"));
            ErrorReport.ShowError(platform, new InvalidOperationException("Second"), "C:/some/file.vmdl_c");

            var lines = Log.ReadFrom(first).Where(line => line.Component == nameof(ErrorReport)).Select(line => $"{line.Category} {line.Message}");
            await Assert.That(string.Join('\n', lines))
                .IsEqualTo("ERROR System.InvalidOperationException: First\nERROR Failed on \"C:/some/file.vmdl_c\": System.InvalidOperationException: Second");
        }

        [Test]
        [NotInParallel(nameof(Automation))]
        public async Task ReportHasTheWholeVersionAndTheBoxAShortOne()
        {
            var productVersion = typeof(Program).GetProperty(nameof(Program.ProductVersion))!;
            var displayVersion = typeof(Program).GetProperty(nameof(Program.DisplayVersion))!;
            platform.PressedButton = "Copy to clipboard";

            try
            {
                productVersion.SetValue(null, "21.2.7125+549c8410691e3cc44a6cd6258bbba7170b1e25bf");
                displayVersion.SetValue(null, "21.2.7125 549c84106");
                ErrorReport.ShowError(platform, new InvalidOperationException("The message"));
            }
            finally
            {
                productVersion.SetValue(null, string.Empty);
                displayVersion.SetValue(null, string.Empty);
            }

            // The graphics card is only known when another test has already used OpenGL
            var graphicsCard = GLEnvironment.GpuRendererAndDriver is { } name ? $" ({name})" : string.Empty;
            var system = $"{RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})";
            await Assert.That(platform.CopiedText!.ReplaceLineEndings("\n"))
                .EndsWith($"\n\nS2V 21.2.7125 549c8410691e3cc44a6cd6258bbba7170b1e25bf on {system}{graphicsCard}\n```\n");
            await Assert.That(platform.BoxText!.ReplaceLineEndings("\n")).EndsWith("\n\nS2V 21.2.7125 549c84106\n[Copy to clipboard] [Close]");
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
                ErrorReport.ShowError(platform, new InvalidOperationException("The message"));
                var report = ReportedErrors.Latest!.ReplaceLineEndings("\n");
                ErrorReport.ShowError(platform, new InvalidOperationException(new string('x', 5000)));

                await Assert.That(report).StartsWith($"{GenericHeading}: The message\n```\nSystem.InvalidOperationException: The message\n");
            }
            finally
            {
                typeof(Automation).GetProperty(nameof(Automation.Port))!.SetValue(null, null);
            }

            await Assert.That(platform.BoxText).IsNull();
            await Assert.That(ReportedErrors.Count - countBefore).IsEqualTo(2);
            await Assert.That(ReportedErrors.Latest).IsEqualTo($"{GenericHeading}: {new string('x', 3000 - GenericHeading.Length - 2)} ...");
        }
#endif
    }
}
