#if DEBUG
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Mcp;
using ValveResourceFormat.UI.Base;

namespace Tests.Viewer
{
    public class McpToolsTest
    {
        private static string SampleTool(
            [Description("A number.")][Range(1, 300)] int wholeNumber,
            [Description("A fraction.")][Range(0.5d, 1d)] float fraction = 0.75f,
            [Description("A choice.")] DayOfWeek day = DayOfWeek.Friday,
            [Description("A text.")] string? text = null,
            CancellationToken cancellationToken = default)
            => string.Create(CultureInfo.InvariantCulture, $"{wholeNumber} {fraction} {day} {text} {cancellationToken.CanBeCanceled}");

        private readonly Tool Sample = new(new object(), typeof(McpToolsTest).GetMethod(nameof(SampleTool), BindingFlags.Static | BindingFlags.NonPublic)!, new ToolAttribute("A sample."));

        [Test]
        public async Task SchemaDescribesTheParameters()
        {
            var expected = JsonNode.Parse("""
                {
                    "type": "object",
                    "properties": {
                        "whole_number": { "type": "integer", "description": "A number.", "minimum": 1, "maximum": 300 },
                        "fraction": { "type": "number", "description": "A fraction.", "minimum": 0.5, "maximum": 1, "default": 0.75 },
                        "day": { "enum": ["sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday"], "description": "A choice.", "default": "friday" },
                        "text": { "type": "string", "description": "A text." }
                    },
                    "required": ["whole_number"]
                }
                """);

            await Assert.That(Sample.Name).IsEqualTo("sample_tool");
            await Assert.That(Sample.Schema.ToJsonString()).IsEqualTo(expected!.ToJsonString());
        }

        [Test]
        [Arguments("""{"wholeNumber": 5, "Fraction": 0.75, "day": "MONDAY", "text": "a"}""", "5 0.75 Monday a True")]
        [Arguments("""{"whole_number": 300, "fraction": 1, "text": null}""", "300 1 Friday  True")]
        public async Task ArgumentsBecomeParameters(string arguments, string expected)
        {
            using var cancel = new CancellationTokenSource();

            var values = Sample.ReadArguments((JsonObject)JsonNode.Parse(arguments)!, cancel.Token);

            await Assert.That(Sample.Run(values)).IsEqualTo(expected);
        }

        [Test]
        [Arguments("""{"text": 5, "other": 1}""", "Unknown argument 'other'. sample_tool takes whole_number, fraction, day, text.")]
        [Arguments("""{"whole_number": 1, "wholeNumber": 1}""", "'wholeNumber' and 'whole_number' are the same argument. Pass only one.")]
        [Arguments("{}", "Missing 'whole_number'.")]
        [Arguments("""{"whole_number": "5"}""", "'whole_number' must be an integer, got \"5\".")]
        [Arguments("""{"whole_number": 5.0}""", "'whole_number' must be an integer, got 5.0.")]
        [Arguments("""{"whole_number": 0}""", "'whole_number' must be at least 1 and at most 300, got 0.")]
        [Arguments("""{"whole_number": 301}""", "'whole_number' must be at least 1 and at most 300, got 301.")]
        [Arguments("""{"whole_number": 1, "fraction": 1e300}""", "'fraction' must be a number, got 1e300.")]
        [Arguments("""{"whole_number": 1, "fraction": 0.5, "day": 1}""", "'day' must be one of sunday, monday, tuesday, wednesday, thursday, friday, saturday, got 1.")]
        [Arguments("""{"whole_number": 1, "fraction": 0.5, "day": "monday, friday"}""", "'day' must be one of sunday, monday, tuesday, wednesday, thursday, friday, saturday, got \"monday, friday\".")]
        [Arguments("""{"whole_number": 1, "fraction": 0.5, "text": 5}""", "'text' must be a string, got 5.")]
        public async Task WrongArgumentsAreExplained(string arguments, string expected)
        {
            var error = await Assert.That(() => Sample.ReadArguments((JsonObject)JsonNode.Parse(arguments)!, default)).Throws<ArgumentException>();

            await Assert.That(error!.Message).IsEqualTo(expected);
        }

        [Test]
        public async Task RepliesLeaveOutWhatIsEmpty()
        {
            var reply = new
            {
                UptimeSeconds = 0,
                Nothing = (string?)null,
                Empty = "",
                NoItems = Array.Empty<int>(),
                Items = new[] { "", "ä<" },
                Rounded = 1.23456f,
                NegativeZero = -0.0001f,
                Infinite = new[] { float.PositiveInfinity },
                Choice = DayOfWeek.Monday,
                Keys = new Dictionary<string, int> { ["ASpelling"] = 1 },
            };

            await Assert.That(JsonSerializer.Serialize(reply, McpJson.Options))
                .IsEqualTo("""{"uptime_seconds":0,"items":["","ä<"],"rounded":1.235,"negative_zero":0,"infinite":[null],"choice":"monday","keys":{"ASpelling":1}}""");
        }

        [Test]
        public async Task ConcurrentToolsAnswerWhileTheUiThreadIsBusy()
        {
            using var app = new TestMcpApp();
            using var free = new ManualResetEventSlim();

            var idleStatus = JsonNode.Parse(await app.Call("get_status"))!;
            app.App.UiQueue.Post(_ => free.Wait(), null);

            // The tool quit runs on the UI thread, which is busy
            var waiting = app.Call("quit");
            var status = JsonNode.Parse(await app.Call("get_status"))!;
            var log = await app.Call("get_log");
            var isWaiting = !waiting.IsCompleted;
            free.Set();

            await Assert.That((int)idleStatus["pid"]!).IsEqualTo(Environment.ProcessId);
            await Assert.That(idleStatus["ui_busy"]).IsNull();
            await Assert.That((string?)status["ui_busy"]).IsEqualTo("The UI thread did not respond within 2s.");
            await Assert.That(log).StartsWith("{\"cursor\":");
            await Assert.That(isWaiting).IsTrue();
            await Assert.That(await waiting).IsEqualTo("""{"closing":true}""");
        }

        [Test]
        public async Task StatusListsTheTabsWithIdsThatNeverComeBack()
        {
            using var app = new TestMcpApp();
            using var reading = new ManualResetEventSlim();

            Tab Add(string title, Func<Tab, Job, Task<View>> open)
            {
                var tab = new Tab(app.App, title, title, AppIcons.ForExtension(""), open);
                app.App.ActiveTabs.Add(tab);
                return tab;
            }

            var first = await app.App.UiQueue.Run(() => Add("first", static (tab, _) => Task.FromResult<View>(new TestView(tab))));
            await app.App.UiQueue.Run(first.Load).Unwrap();
            await app.App.UiQueue.Run(() => Add("slow", async (tab, job) =>
            {
                await job.Run(() => reading.Wait(TimeSpan.FromSeconds(10)));
                return new TestView(tab);
            }));

            var before = JsonNode.Parse(await app.Call("get_status"))!["tabs"]!.AsArray();
            await app.App.UiQueue.Run(() =>
            {
                app.App.ActiveTabs.Close(first);
                return Add("first", static (tab, _) => Task.FromResult<View>(new TestView(tab)));
            });
            var after = JsonNode.Parse(await app.Call("get_status"))!["tabs"]!.AsArray();
            reading.Set();

            var firstId = (int)before[0]!["tab"]!;
            await Assert.That(before[0]!.ToJsonString()).IsEqualTo($$"""{"tab":{{firstId}},"title":"first"}""");
            await Assert.That(before[1]!.ToJsonString()).IsEqualTo($$"""{"tab":{{firstId + 1}},"title":"slow","active":true,"loading":true}""");
            await Assert.That((int)after[0]!["tab"]!).IsEqualTo(firstId + 1);
            await Assert.That((int)after[1]!["tab"]!).IsEqualTo(firstId + 2);
        }

        [Test]
        public async Task WrongCallWaitsForItsTurn()
        {
            using var app = new TestMcpApp();

            var running = app.Eval("App.Windows[0].PlatformWindow.Size = new(12, 34); System.Threading.Thread.Sleep(60000);", timeout: 60, id: 1);
            var hasBegun = SpinWait.SpinUntil(() => app.App.Windows[0].PlatformWindow.Size.Width == 12, TimeSpan.FromSeconds(30));

            // get_status takes two seconds while the UI thread is busy, enough time for the wrong call to answer
            var wrong = app.Call("eval", [], id: 2);
            await app.Call("get_status", id: 3);
            var isWaiting = !wrong.IsCompleted;
            await app.Cancel(running, 1);

            await Assert.That(hasBegun).IsTrue();
            await Assert.That(isWaiting).IsTrue();
            await Assert.That(await wrong).IsEqualTo("ERROR Pass exactly one of 'code' and 'path'.");
        }

        [Test]
        public async Task UnexpectedFailureIsLoggedAsAnError()
        {
            using var app = new TestMcpApp();
            var since = Log.Count;

            // No picture can have this size
            app.SetSize(new Size(1_000_000, 1_000_000));
            var reply = await app.Call("screenshot_window");

            await Assert.That(reply).StartsWith("ERROR Unexpected Exception: ");
            await Assert.That(Log.ReadFrom(since).Any(line => line.Category == Log.Category.ERROR && line.Message.StartsWith("screenshot_window failed unexpectedly: System.Exception: ", StringComparison.Ordinal))).IsTrue();
        }

        [Test]
        public async Task CancelledCallIsNotLogged()
        {
            using var app = new TestMcpApp();
            using var free = new ManualResetEventSlim();
            var since = Log.Count;

            app.App.UiQueue.Post(_ => free.Wait(), null);
            var call = app.Call("quit");
            await app.Cancel(call, 1);
            free.Set();

            await Assert.That(await call).IsEqualTo("ERROR The call was cancelled.");
            await Assert.That(Log.ReadFrom(since).Any(line => line.Component == nameof(McpTools) && line.Message.StartsWith("quit ", StringComparison.Ordinal))).IsFalse();
        }

        [Test]
        public async Task WorkThatTimedOutNeverRuns()
        {
            using var app = new TestMcpApp();
            using var free = new ManualResetEventSlim();
            var hasRun = false;

            app.App.UiQueue.Post(_ => free.Wait(), null);
            var work = app.App.OnUi(() => hasRun = true, CancellationToken.None, TimeSpan.FromMilliseconds(50));

            await Assert.That(async () => await work).Throws<ToolException>();

            free.Set();
            await app.App.OnUi(() => true, CancellationToken.None);
            await Assert.That(hasRun).IsFalse();
        }

        [Test]
        [NotInParallel(nameof(Log))]
        public async Task LogJoinsRepeatedLines()
        {
            const string Component = nameof(LogJoinsRepeatedLines);

            using var app = new TestMcpApp();
            var since = Log.Count;

            Log.Warn(Component, "repeated");
            Log.Debug(Component, "a debug line");
            Log.Error(Component, "an error\nof two lines");
            Log.Info(Component, "an information line");
            Log.Warn(Component, "repeated");

            await Assert.That(await Read(new() { ["level"] = "debug" }))
                .IsEqualTo($"D [{Component}] a debug line|E [{Component}] an error\nof two lines|I [{Component}] an information line|W [{Component}] repeated (x2)");
            await Assert.That(await Read([])).IsEqualTo($"E [{Component}] an error\nof two lines|W [{Component}] repeated (x2)");
            await Assert.That(await Read(new() { ["exclude"] = "TWO" })).IsEqualTo($"W [{Component}] repeated (x2)");
            await Assert.That(await Read(new() { ["limit"] = 1 })).IsEqualTo($"W [{Component}] repeated (x2)");

            var limited = JsonNode.Parse(await app.Call("get_log", new() { ["since"] = since, ["include"] = Component, ["limit"] = 1 }))!;
            await Assert.That((int)limited["omitted"]!).IsEqualTo(1);

            var rest = JsonNode.Parse(await app.Call("get_log", new() { ["since"] = (int)limited["cursor"]!, ["include"] = Component, ["level"] = "debug" }))!;
            await Assert.That(rest["lines"]).IsNull();

            // Returns the lines without the time, and only those of the test, because other tests may log too
            async Task<string> Read(JsonObject arguments)
            {
                arguments["since"] = since;
                arguments["include"] = Component;
                var reply = JsonNode.Parse(await app.Call("get_log", arguments))!;
                return string.Join('|', reply["lines"]!.AsArray().Select(line => ((string)line!)["12:34:56.789 ".Length..]));
            }
        }

        [Test]
        [NotInParallel(nameof(Log))]
        public async Task LogGivesAtMostItsNewestLines()
        {
            const int LineCount = 20_010;

            using var app = new TestMcpApp();
            var since = Log.Count;

            for (var i = 0; i < LineCount; i++)
            {
                Log.Debug(nameof(LogGivesAtMostItsNewestLines), $"line {i}");
            }

            var reply = JsonNode.Parse(await app.Call("get_log", new() { ["since"] = since, ["level"] = "debug", ["limit"] = LineCount }))!;
            var beyond = JsonNode.Parse(await app.Call("get_log", new() { ["since"] = long.MaxValue }))!;

            await Assert.That((string)reply["lines"]!.AsArray()[^1]!).IsNotEmpty();
            await Assert.That((int)reply["cursor"]! - since - (int)reply["dropped"]!).IsEqualTo(20_000);
            await Assert.That(beyond["lines"]).IsNull();
            await Assert.That((int)beyond["cursor"]!).IsGreaterThanOrEqualTo(since + LineCount);
        }

        [Test]
        [Arguments("get_log", """{"include": "*.vmdl"}""", "'include' is a regular expression, not a wildcard.")]
        [Arguments("get_log", """{"exclude": "("}""", "'exclude' is a regular expression, not a wildcard.")]
        [Arguments("screenshot_window", """{"path": "relative.png"}""", "'path' must be absolute, got 'relative.png'.")]
        [Arguments("eval", "{}", "Pass exactly one of 'code' and 'path'.")]
        [Arguments("eval", """{"code": "", "path": "script.cs"}""", "Pass exactly one of 'code' and 'path'.")]
        [Arguments("eval", """{"path": "missing.cs"}""", "Could not find file '")]
        public async Task FailuresOfTheCallerAreExplainedAndLogged(string tool, string arguments, string expected)
        {
            using var app = new TestMcpApp();
            var since = Log.Count;

            var reply = await app.Call(tool, (JsonObject)JsonNode.Parse(arguments)!);

            await Assert.That(reply).StartsWith($"ERROR {expected}");
            await Assert.That(Log.ReadFrom(since).Any(line => line.Category == Log.Category.INFO && line.Message.StartsWith($"{tool} failed: {expected}", StringComparison.Ordinal))).IsTrue();
        }

        [Test]
        public async Task ScreenshotHasTheSizeOfTheWindow()
        {
            using var app = new TestMcpApp();
            var path = Path.Combine(Path.GetTempPath(), $"{nameof(ScreenshotHasTheSizeOfTheWindow)}-{Environment.ProcessId}.png");

            try
            {
                app.SetSize(new Size(2000, 501));
                var result = await app.CallForResult("screenshot_window", new() { ["path"] = path });

                await Assert.That((string)result["content"]![0]!["text"]!).IsEqualTo("""{"width":2000,"height":501}""");
                await Assert.That((string)result["content"]![1]!["mimeType"]!).IsEqualTo("image/jpeg");
                await Assert.That(DecodeSize(await File.ReadAllBytesAsync(path))).IsEqualTo((SKEncodedImageFormat.Png, 2000, 501));
                await Assert.That(DecodeSize(result["content"]![1]!["data"]!.GetValue<string>())).IsEqualTo((SKEncodedImageFormat.Jpeg, 1600, 401));

                result = await app.CallForResult("screenshot_window", new() { ["path"] = path, ["scale"] = 0.1 });

                await Assert.That((string)result["content"]![0]!["text"]!).IsEqualTo("""{"width":200,"height":50}""");
                await Assert.That(DecodeSize(await File.ReadAllBytesAsync(path))).IsEqualTo((SKEncodedImageFormat.Png, 200, 50));
                await Assert.That(DecodeSize(result["content"]![1]!["data"]!.GetValue<string>())).IsEqualTo((SKEncodedImageFormat.Jpeg, 200, 50));
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static (SKEncodedImageFormat Format, int Width, int Height) DecodeSize(string base64) => DecodeSize(Convert.FromBase64String(base64));

        private static (SKEncodedImageFormat Format, int Width, int Height) DecodeSize(byte[] file)
        {
            using var stream = new MemoryStream(file);
            using var codec = SKCodec.Create(stream);
            return (codec.EncodedFormat, codec.Info.Width, codec.Info.Height);
        }

        [Test]
        public async Task QuitRepliesAndClosesTheApp()
        {
            using var app = new TestMcpApp();

            await Assert.That(await app.Call("quit")).IsEqualTo("""{"closing":true}""");

            app.Join();
            await Assert.That(app.App.IsClosed).IsTrue();
        }
    }
}
#endif
