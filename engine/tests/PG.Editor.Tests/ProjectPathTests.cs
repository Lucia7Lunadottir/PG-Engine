using PG.Editor;
using PG.Editor.ProjectFiles;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>Её 16.12: в «Проекте» нужна настоящая строка пути — кнопки папок и ввод пути текстом.</summary>
public class ProjectPathTests
{
    [Fact]
    public void Crumbs_go_to_their_folder()
    {
        var path = new ProjectPath();
        string? went = null;
        path.Entered += p => went = p;
        path.Show("Assets", "Models/Trees");
        Assert.Equal(["Assets", "Models", "Trees"], path.Crumbs.Select(b => b.text));
        path.Go("Assets/Models");
        Assert.Equal("Models", went);
        path.Go("Assets");
        Assert.Equal("", went);
    }

    [Fact]
    public void Typed_path_with_or_without_project_name()
    {
        var path = new ProjectPath();
        string? went = null;
        path.Entered += p => went = p;
        path.Show("Assets", "");
        path.Go(@"Assets\Sounds\");
        Assert.Equal("Sounds", went);
        path.Go("Models/Trees");
        Assert.Equal("Models/Trees", went);
    }

    [Fact]
    public void Missing_folder_keeps_the_text_and_turns_red()
    {
        var path = new ProjectPath();
        path.Entered += _ => throw new EditorException("no folder");
        path.Show("Assets", "");
        path.Go("Assets/Nope");
        Assert.True(path.Typing);
        Assert.Contains("pj-path-bad", path.Text.GetClasses());
    }
}
