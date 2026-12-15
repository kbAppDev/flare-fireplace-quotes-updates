using System.Xml.Linq;
using Xunit;

namespace FlareQuotes.Tests.UiRefreshTests;

public sealed class ResourceReviewContractTests
{
    [Fact]
    public void ReviewShowsResourceNamesAndExposesTheUrlThroughTheTooltipAndCopyAction()
    {
        var xaml = LoadMainWindow();
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var row = Assert.Single(xaml.Descendants(), item => (string?)item.Attribute(x + "Name") == "ReadOnlyRow");
        var open = Assert.Single(row.Descendants(), item => (string?)item.Attribute(x + "Name") == "OpenResourceButton");
        var copy = Assert.Single(row.Descendants(), item => (string?)item.Attribute(x + "Name") == "CopyResourceButton");

        Assert.Equal("Button", open.Name.LocalName);
        Assert.Equal("{Binding IsValid}", (string?)open.Attribute("IsEnabled"));
        Assert.Equal("{Binding Url}", (string?)open.Attribute("ToolTip"));
        Assert.Equal("{Binding Url}", (string?)open.Attribute("AutomationProperties.HelpText"));
        Assert.Equal("OpenReviewResource_Click", (string?)open.Attribute("Click"));
        Assert.Equal("CopyReviewResource_Click", (string?)copy.Attribute("Click"));
        Assert.Contains(open.Descendants(), item => (string?)item.Attribute("Text") == "{Binding Item}");
        Assert.DoesNotContain(row.Descendants(), item => item.Name.LocalName == "TextBox");
    }

    private static XDocument LoadMainWindow()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var path = Path.Join(directory.FullName, "FlareQuotes.App", "Views", "MainWindow.xaml");
            if (File.Exists(path))
                return XDocument.Load(path);
        }

        throw new FileNotFoundException("Could not locate the main window for the review links contract test.");
    }
}
