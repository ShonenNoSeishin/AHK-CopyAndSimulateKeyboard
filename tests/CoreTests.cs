using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using CopyAndSimulateKeyboard.Core;
using Xunit;

public class LayoutTests
{
    public static IEnumerable<object[]> Ids => KeyboardLayout.All.Select(l => new object[] { l.Id });

    [Theory, MemberData(nameof(Ids))]
    public void Every_printable_ascii_character_can_be_typed(string id)
    {
        var plan = TextPlan.Create(new string(Enumerable.Range(32, 95).Select(i => (char)i).ToArray()), KeyboardLayout.Get(id), TypingMode.Physical);
        Assert.Empty(plan.Problems);
        Assert.Equal(95, plan.Characters.Count);
    }

    [Theory, MemberData(nameof(Ids))]
    public void No_two_characters_use_the_same_keys(string id)
    {
        var layout = KeyboardLayout.Get(id);
        var all = layout.Characters.Select(c => { layout.TryGet(c, out var s); return string.Join(",", s); }).ToList();
        Assert.Equal(all.Count, all.Distinct().Count());
    }

    [Fact]
    public void French_accents_can_be_typed_on_azerty()
    {
        foreach (var id in new[] { "fr-be", "fr", "fr-linux" })
            Assert.Empty(TextPlan.Create("éèàùçâêîôûëïüÿÊÂÎÔÛËÏÜ€µ§°²£", KeyboardLayout.Get(id), TypingMode.Physical).Problems);
    }

    [Fact]
    public void Characters_that_were_wrong_in_v1_use_the_us_keys()
    {
        void Is(char c, Stroke expected) { KeyboardLayout.Get("us").TryGet(c, out var s); Assert.Equal(new[] { expected }, s); }
        Is('1', new Stroke(0x02)); Is('!', new Stroke(0x02, shift: true));
        Is('[', new Stroke(0x1A)); Is('{', new Stroke(0x1A, shift: true));
        Is('.', new Stroke(0x34)); Is('~', new Stroke(0x29, shift: true));
    }

    [Fact]
    public void Probe_tells_layouts_apart()
    {
        Assert.Equal("a§µ=", KeyboardLayout.Get("fr-be").Probe);
        Assert.Equal("a-*!", KeyboardLayout.Get("fr").Probe);
        Assert.Equal("q6\\/", KeyboardLayout.Get("us").Probe);
        Assert.Equal("q6#/", KeyboardLayout.Get("uk").Probe);
    }
}

public class PlanTests
{
    private static TextPlan Plan(string t, string id = "us", TypingMode m = TypingMode.Physical, bool drop = false) =>
        TextPlan.Create(t, KeyboardLayout.Get(id), m, drop);

    [Theory]
    [InlineData("a\r\nb"), InlineData("a\nb"), InlineData("a\rb")]
    public void Every_line_ending_is_one_enter(string text)
    {
        Assert.Equal(1, Plan(text).EnterCount);
        Assert.Equal(1, Plan(text, m: TypingMode.Character).EnterCount);
    }

    [Fact] public void Final_enter_can_be_dropped() => Assert.Equal(1, Plan("a\r\nb\r\n", drop: true).EnterCount);

    [Fact] public void Decomposed_accents_are_composed() => Assert.Single(Plan("e\u0301", "fr-be").Characters);

    [Fact]
    public void Untypable_characters_are_reported_with_their_replacement()
    {
        var p = Plan("a\u2019b\u2026é😀\0é");
        Assert.Equal(new[] { "\u2019", "\u2026", "é", "😀", "\0" }, p.Problems.Select(x => x.Text));
        Assert.Equal(new[] { "'", "...", "", "", "" }, p.Problems.Select(x => x.Replacement));
        Assert.Equal(2, p.Problems.Single(x => x.Text == "é").Count);
        Assert.Equal(6, p.Characters.Count);
    }

    [Fact]
    public void Character_mode_sends_everything_even_emoji()
    {
        var p = Plan("é😀\t", m: TypingMode.Character);
        Assert.Empty(p.Problems);
        Assert.Equal(new[] { 1, 2, 1 }, p.Characters.Select(c => c.Length));
        Assert.Equal(new Stroke(Scan.Tab), p.Characters[2][0]);
    }

    [Fact] public void Broken_surrogates_do_not_crash()
    {
        Assert.Single(Plan("\ud83d").Problems);
        Assert.Single(Plan("\ud83d", m: TypingMode.Character).Problems);
    }
}

/// <summary>A console that decodes what it receives, and loses events when its small key queue overflows.</summary>
class FakeConsole : ITypingHost
{
    public readonly HashSet<string> Down = new();
    public readonly List<KeyEvent> Log = new();
    public int MaxBurst, Sends, Slept, FocusLostAt = -1, HungAt = -1, FailAt = -1, HeldPolls;
    private int _burst;
    public Action? OnSend;

    public void Send(KeyEvent[] events)
    {
        if (++Sends == FailAt) throw new InvalidOperationException();
        _burst += events.Length; MaxBurst = Math.Max(MaxBurst, _burst);
        foreach (var e in events)
        {
            Log.Add(e);
            string k = e.Code + "/" + e.Extended + "/" + e.Unicode;
            if (e.Up) Down.Remove(k); else Down.Add(k);
        }
        OnSend?.Invoke();
    }
    public void Sleep(int ms) { Slept += ms; if (ms > 0) _burst = 0; }
    public bool TargetHasFocus() => FocusLostAt < 0 || Sends < FocusLostAt;
    public bool UserHoldsModifier() => HeldPolls-- > 0;
    public bool WaitForTarget() => HungAt < 0 || Sends < HungAt;
}

public class EngineTests
{
    private static TypingResult Run(FakeConsole c, string text, CancellationToken ct = default, Speed speed = Speed.Fast) =>
        new TypingEngine(c, Pace.For(speed)).Run(TextPlan.Create(text, KeyboardLayout.Get("fr-be"), TypingMode.Physical).Characters, ct);

    [Theory]
    [InlineData(Speed.Fast), InlineData(Speed.Normal), InlineData(Speed.Slow)]
    public void Huge_text_never_floods_the_target_nor_leaves_a_key_down(Speed speed)
    {
        var c = new FakeConsole();
        string text = string.Concat(Enumerable.Repeat("Ab1{[~ê\n", 12500));
        var r = Run(c, text, speed: speed);
        Assert.Equal(StopReason.Completed, r.Reason);
        Assert.Equal(100000, r.Typed);
        Assert.True(c.MaxBurst <= 10, "burst " + c.MaxBurst);
        Assert.Empty(c.Down);
    }

    [Fact]
    public void Every_way_of_stopping_leaves_no_key_down()
    {
        for (int at = 1; at < 40; at++)
        {
            var c = new FakeConsole { FocusLostAt = at };
            Assert.Equal(StopReason.FocusLost, Run(c, new string('A', 100)).Reason);
            Assert.Empty(c.Down);

            c = new FakeConsole { HungAt = at };
            Assert.Equal(StopReason.NotResponding, Run(c, new string('A', 100)).Reason);
            Assert.Empty(c.Down);

            c = new FakeConsole { FailAt = at };
            Assert.Equal(StopReason.SendFailed, Run(c, new string('[', 100)).Reason);
            Assert.Empty(c.Down);

            var cts = new CancellationTokenSource(); int n = 0, limit = at;
            c = new FakeConsole { OnSend = () => { if (++n == limit) cts.Cancel(); } };
            Assert.Equal(StopReason.Cancelled, Run(c, new string('A', 100), cts.Token).Reason);
            Assert.Empty(c.Down);
        }
    }

    [Fact]
    public void Nothing_is_pressed_in_another_window_after_focus_is_lost()
    {
        var c = new FakeConsole { FocusLostAt = 10 };
        Run(c, new string('A', 100));
        Assert.All(c.Log.Skip(c.Log.FindLastIndex(e => !e.Up) + 1), e => Assert.True(e.Up));
        Assert.Equal(5, c.Log.Count(e => !e.Up && e.Code == 0x10));
    }

    [Fact]
    public void Waits_for_the_user_to_release_modifiers_then_gives_up()
    {
        var c = new FakeConsole { HeldPolls = 5 };
        Assert.Equal(StopReason.Completed, Run(c, "a").Reason);
        c = new FakeConsole { HeldPolls = int.MaxValue };
        var r = Run(c, "a");
        Assert.Equal(StopReason.KeysHeld, r.Reason);
        Assert.Equal(0, r.Typed);
    }
}

public class SettingsTests
{
    [Fact]
    public void Round_trip()
    {
        var s = new Settings { Hotkey = Hotkey.Fallback, Language = "en", ConfirmEnter = false, ConfirmLength = 0, DropFinalEnter = true };
        s.Default.Layout = "us";
        s.Apps["mstsc.exe"] = new Profile { Layout = "uk", Mode = TypingMode.Character, Speed = Speed.Slow };
        var c = s.Clone();
        Assert.Equal(s.Serialize(), c.Serialize());
        Assert.Equal("uk", c.For("MSTSC.EXE").Layout);
        Assert.Equal("us", c.For("other.exe").Layout);
        Assert.Equal("us", c.For(null).Layout);
    }

    [Theory]
    [InlineData(""), InlineData("garbage"), InlineData("[general]\nhotkey=V\nlayout=xx\nspeed=99\nconfirmLength=-4\nlanguage=zz"), InlineData("[]\n=\n[")]
    public void Damaged_file_gives_defaults(string text) => Assert.Equal(new Settings().Serialize(), Settings.Parse(text).Serialize());

    [Fact]
    public void Save_and_load()
    {
        string dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()), file = Path.Combine(dir, "s.ini");
        try
        {
            new Settings().Save(file);
            new Settings { Language = "fr" }.Save(file);
            Assert.Equal("fr", Settings.Load(file).Language);
            Assert.Single(Directory.GetFiles(dir));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData("Ctrl+Shift+V", true), InlineData("ctrl + alt + v", true), InlineData("F9", true), InlineData("F12", false)]
    [InlineData("V", false), InlineData("Shift+V", false), InlineData("Ctrl+", false), InlineData("Win+V", false)]
    public void Hotkeys(string text, bool valid) => Assert.Equal(valid, Hotkey.Parse(text) != null);

    [Fact] public void Function_key_code() => Assert.Equal(0x78, Hotkey.Parse("F9")!.VirtualKey);
}
