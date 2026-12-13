using System.Drawing;
using TabletMonitor;

namespace TabletMonitor.Tests;

public class InputTests
{
    static readonly Rectangle Monitor = new(-1280, -100, 1280, 800);
    readonly TouchContacts _contacts = new();

    static Touch Down(float x, float y, byte id = 0) => new(id, TouchState.Down, x, y);
    static Touch Move(float x, float y, byte id = 0) => new(id, TouchState.Move, x, y);
    static Touch Up(float x, float y, byte id = 0) => new(id, TouchState.Up, x, y);

    // a group between [] is one injection: all the contacts alive at that moment
    static string Text(IReadOnlyList<Contact[]> frames) => string.Join(" ", frames.Select(f =>
        "[" + string.Join(" ", f.Select(c => $"{c.Id}:{c.Flags switch
        {
            0x10006 => "down",
            0x20006 => "move",
            0x40000 => "up",
            0x48000 => "cancelled",
            _ => c.Flags.ToString("x"),
        }}@{c.Point.X},{c.Point.Y}")) + "]"));

    string Play(params Touch[] events) => string.Join(" ", events.Select(t => Text(_contacts.Handle(t, Monitor))).Where(s => s != ""));

    [Fact]
    public void A_tap_is_a_contact_going_down_and_up_on_the_right_monitor() => Assert.Equal(
        "[0:down@-1280,-100] [0:up@-1280,-100]", Play(Down(0, 0), Up(0, 0)));

    [Fact]
    public void Every_injection_carries_all_fingers()
    {
        Play(Down(0, 0));
        Assert.Equal("[0:move@-1280,-100 1:down@-1,699]", Play(Down(1, 1, 1)));
        Assert.Equal("[0:move@-1,699 1:move@-1,699]", Play(Move(1, 1)));
    }

    [Fact]
    public void If_the_finger_lifts_elsewhere_it_moves_there_first()
    {
        // Windows rejects an "up" at a point different from the last one reported
        Play(Down(0, 0));
        Assert.Equal("[0:move@-1,699] [0:up@-1,699]", Play(Up(1, 1)));
        Assert.False(_contacts.FingersDown);
    }

    [Fact]
    public void A_still_finger_must_be_repeated_or_Windows_cancels_it()
    {
        Assert.Empty(_contacts.Tick());
        Play(Down(0, 0));
        Assert.True(_contacts.FingersDown);
        Assert.Equal("[0:move@-1280,-100]", Text(_contacts.Tick()));
    }

    [Fact]
    public void Cancel_or_disconnect_lifts_all_fingers()
    {
        Play(Down(0, 0), Down(1, 1, 1));
        Assert.Equal("[0:cancelled@-1280,-100 1:cancelled@-1,699]", Play(new Touch(0, TouchState.Cancel, 0, 0)));
        Assert.Empty(_contacts.Release());
    }

    [Fact]
    public void Ignores_unknown_fingers_and_those_past_the_tenth()
    {
        Assert.Equal("", Play(Move(0, 0), Up(0, 0)));
        for (byte id = 0; id < 10; id++) Play(Down(0, 0, id));
        Assert.Equal("", Play(Down(0, 0, 10)));
    }

    [Fact]
    public void After_the_touch_the_cursor_goes_back()
    {
        var home = new CursorHome();
        home.Save(new Point(10, 20));
        home.Save(new Point(999, 999));                  // a second touch right after: the first one counts
        Assert.Null(home.Due(fingersDown: true, 1000));
        Assert.Null(home.Due(fingersDown: false, 2000)); // the wait starts from here
        Assert.Null(home.Due(fingersDown: false, 2099));
        Assert.Equal(new Point(10, 20), home.Due(fingersDown: false, 2100));
        Assert.Null(home.Due(fingersDown: false, 3000));
    }

    [Fact]
    public void The_touch_structure_has_the_size_Windows_accepts() =>
        Assert.Equal(IntPtr.Size == 8 ? 152 : 144, Input.StructSize);

    [Fact]
    public void Reads_the_touch_message() => Assert.Equal(
        new Touch(1, TouchState.Up, 0.5f, 2f),
        Touch.Parse([1, 2, 0x3f, 0, 0, 0, 0x40, 0, 0, 0]));
}
