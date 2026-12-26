#if DEBUG
using System.Drawing;
using System.IO;
using System.Threading.Tasks;

namespace Tests.Viewer
{
    public class EvalToolTest
    {
        [Test]
        [Arguments("", "null")]
        [Arguments("return 1.0 / 3;", "0.3333333333333333")]
        [Arguments("return new { LongName = (string)null, Empty = \"\", None = new int[0], Number = float.NaN, Day = DayOfWeek.Monday };", """{"empty":"","none":[],"number":"NaN","day":"monday"}""")]
        [Arguments("return new Vector3(1.23456f, 2, 3);", """{"x":1.23456,"y":2,"z":3}""")]
        [Arguments("using System.Globalization;\nreturn new Mine(CultureInfo.InvariantCulture.Name);\n\nrecord Mine(string Text);", """{"text":""}""")]
        public async Task ResultIsJson(string code, string expected)
        {
            using var app = new TestMcpApp();

            await Assert.That(await app.Eval(code)).IsEqualTo(expected);
        }

        [Test]
        public async Task ScriptChangesPrivateFieldsOnTheUiThread()
        {
            using var app = new TestMcpApp();

            await app.Eval("App.Windows[0].PlatformWindow.RefreshTicks = 12; State[\"Thread\"] = System.Threading.Thread.CurrentThread.Name;");

            await Assert.That(app.App.Windows[0].PlatformWindow.RefreshInterval.Ticks).IsEqualTo(12);
            await Assert.That(await app.Eval("return State[\"Thread\"];")).IsEqualTo("\"UiThread\"");
        }

        [Test]
        [Arguments("return new string('x', 49998);", "\"xxx")]
        [Arguments("return new string('x', 49999);", "ERROR The result is 50001 characters, over the limit of 50000.")]
        [Arguments("return (nint)5;", "ERROR The result cannot be serialized: NotSupportedException: ")]
        [Arguments("using System.Text;\n\nreturn nothing;", "ERROR The script does not compile, with 1 errors:\neval.cs(3,8): error CS0103: ")]
        [Arguments("return 1;\n\nclass Mine\n{\n    int Field = nothing;\n}", "ERROR The script does not compile, with 1 errors:\neval.cs(5,17): error CS0103: ")]
        [Arguments("throw new OperationCanceledException(\"mine\");", "ERROR The script threw System.OperationCanceledException: mine")]
        public async Task FailuresAreExplained(string code, string expected)
        {
            using var app = new TestMcpApp();

            await Assert.That(await app.Eval(code)).StartsWith(expected);
        }

        [Test]
        public async Task StackTraceEndsAtTheLineOfTheScript()
        {
            using var app = new TestMcpApp();

            await Assert.That(await app.Eval("var x = 1;\nthrow new InvalidOperationException(\"test\");")).EndsWith("eval.cs:line 2\r");
        }

        [Test]
        public async Task ScriptComesFromAFile()
        {
            using var app = new TestMcpApp();
            var name = $"{nameof(ScriptComesFromAFile)}-{Environment.ProcessId}.cs";
            var path = Path.Combine(Path.GetTempPath(), name);

            async Task<string> Run(string code)
            {
                await File.WriteAllTextAsync(path, code);
                return await app.Call("eval", new() { ["path"] = path });
            }

            try
            {
                await Assert.That(await Run("return \"ä\";")).IsEqualTo("\"ä\"");
                await Assert.That(await Run("\nreturn nothing;")).StartsWith($"ERROR The script does not compile, with 1 errors:\n{name}(2,8): error CS0103: ");
                await Assert.That(await Run("\nthrow new InvalidOperationException(\"test\");")).EndsWith($"{name}:line 2\r");
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public async Task ScriptThatCannotBeStoppedEndsItsCall()
        {
            using var app = new TestMcpApp();

            // An abort doesn't stop a finally block, so end the loop with the new size below
            var reply = await app.Eval("try { while (true) { } } finally { while (App.Windows[0].PlatformWindow.Size.Width != 1) { System.Threading.Thread.Sleep(10); } }", timeout: 1);
            app.SetSize(new Size(1, 1));

            await Assert.That(reply).IsEqualTo("ERROR The UI thread did not respond within 4s.");
            await Assert.That(await app.Eval("return 1;")).IsEqualTo("1");
        }

        [Test]
        [Arguments("while (true) { }")]
        [Arguments("System.Threading.Thread.Sleep(60000);")]
        [Arguments("while (true) { try { while (true) { } } catch { } }")]
        public async Task ScriptThatTakesTooLongIsStopped(string code)
        {
            using var app = new TestMcpApp();

            await Assert.That(await app.Eval(code, timeout: 1)).StartsWith("ERROR The script was aborted after 1s");
            await Assert.That(await app.Eval("return 1;")).IsEqualTo("1");
        }

        [Test]
        public async Task CancelStopsTheScript()
        {
            using var app = new TestMcpApp();

            // A finished call with the same id must not get the cancel
            await app.Eval("return 1;", id: 5);

            var call = app.Eval("while (true) { }", timeout: 60, id: 5);
            await app.Cancel(call, 5);

            await Assert.That(await call).IsEqualTo("ERROR The call was cancelled.");
            await Assert.That(await app.Eval("return 1;")).IsEqualTo("1");
        }
    }
}
#endif
