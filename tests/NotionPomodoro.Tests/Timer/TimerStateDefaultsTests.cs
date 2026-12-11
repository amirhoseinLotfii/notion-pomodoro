using NotionPomodoro;
using Xunit;

namespace NotionPomodoro.Tests.Timer;

public sealed class TimerStateDefaultsTests
{
    [Fact]
    public void TimerState_DefaultsToTestDataMode() =>
        Assert.Equal("Test", new NotionPomodoro.TimerState().DataMode);
}
