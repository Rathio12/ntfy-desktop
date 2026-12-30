using NtfyTray.Core;

namespace NtfyTray.Core.Tests;

public class PopupStackTests
{
    [Fact]
    public void Popups_stay_until_removed_and_extras_wait_their_turn()
    {
        var stack = new PopupStack<string> { Capacity = 2 };
        stack.Push("a");
        stack.Push("b");
        stack.Push("c");

        Assert.Equal(["a", "b"], stack.Visible);
        Assert.Equal(1, stack.Waiting);

        stack.Remove("a");

        Assert.Equal(["b", "c"], stack.Visible);
        Assert.Equal(0, stack.Waiting);
    }

    [Fact]
    public void There_is_always_room_for_one()
    {
        var stack = new PopupStack<string> { Capacity = 0 };
        stack.Push("a");
        Assert.Equal(["a"], stack.Visible);
    }

    [Fact]
    public void Clear_dismisses_shown_and_waiting()
    {
        var stack = new PopupStack<string> { Capacity = 1 };
        stack.Push("a");
        stack.Push("b");
        stack.Clear();
        Assert.Empty(stack.Visible);
        Assert.Equal(0, stack.Waiting);
    }
}
