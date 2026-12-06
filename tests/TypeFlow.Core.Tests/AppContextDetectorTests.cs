using TypeFlow.Core.Models;
using Xunit;

namespace TypeFlow.Core.Tests;

public sealed class AppContextDetectorTests
{
    [Theory]
    [InlineData("Code", "Program.cs - Visual Studio Code", AppCategory.Coding)]
    [InlineData("wt", "PowerShell", AppCategory.Coding)]
    [InlineData("outlook", "Inbox - Work", AppCategory.Email)]
    [InlineData("chrome", "Inbox (3) - user@gmail.com - Gmail", AppCategory.Email)]
    [InlineData("chrome", "Pull Request #42 · GitHub", AppCategory.Coding)]
    [InlineData("slack", "#engineering", AppCategory.Chat)]
    [InlineData("obsidian", "Daily Note", AppCategory.Document)]
    [InlineData("notepad", "Untitled - Notepad", AppCategory.General)]
    public void Classify_MapsProcessAndTitleAccurately(string process, string title, AppCategory expected)
    {
        Assert.Equal(expected, ActiveWindowContext.Classify(process, title));
    }
}
