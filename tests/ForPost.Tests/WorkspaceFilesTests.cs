using ForPost.Files;

namespace ForPost.Tests;

public sealed class WorkspaceFilesTests : IDisposable
{
    private readonly TempDirs _dirs = new();

    public void Dispose() => _dirs.Dispose();

    private WorkspaceFiles Files(int cap = 100_000) =>
        new(_dirs.Settings(s => s with { MaxOutputChars = cap }));

    [Fact]
    public void Write_then_read_round_trips_text_and_creates_folders()
    {
        var files = Files();
        var written = files.Write("a/b/note.txt", "hello", FileEncoding.Text);
        Assert.Equal(5, written.Value!.Size);
        var read = files
            .Read("a/b/note.txt", FileEncoding.Text, 0, null)
            .Value!;
        Assert.Equal("hello", read.Content);
        Assert.False(read.Truncated);
    }

    [Fact]
    public void Reads_are_bounded_slices_that_paginate()
    {
        var files = Files(cap: 4);
        files.Write("big.txt", "0123456789", FileEncoding.Text);
        var first = files.Read("big.txt", FileEncoding.Text, 0, null).Value!;
        Assert.Equal(
            ("0123", 4L, true, 10L),
            (first.Content, first.NextOffset, first.Truncated, first.Size)
        );
        var last = files.Read("big.txt", FileEncoding.Text, 8, 100).Value!;
        Assert.Equal(
            ("89", 10L, false),
            (last.Content, last.NextOffset, last.Truncated)
        );
    }

    [Fact]
    public void Base64_round_trips_binary()
    {
        var files = Files();
        var payload = Convert.ToBase64String([0, 1, 2, 255]);
        files.Write("bin.dat", payload, FileEncoding.Base64);
        Assert.Equal(
            payload,
            files.Read("bin.dat", FileEncoding.Base64, 0, null).Value!.Content
        );
        Assert.Equal(
            400,
            files
                .Write("bad.dat", "not base64!", FileEncoding.Base64)
                .Error!.Code
        );
    }

    [Theory]
    [InlineData("../outside.txt")]
    [InlineData("/etc/passwd")]
    [InlineData("a/../../outside.txt")]
    public void Paths_outside_the_workspace_are_rejected(string path) =>
        Assert.Equal(
            403,
            Files().Write(path, "x", FileEncoding.Text).Error!.Code
        );

    [Fact]
    public void A_sibling_with_the_workspace_name_as_prefix_is_rejected()
    {
        var sibling = Path.GetFileName(_dirs.Workspace) + "-evil/x.txt";
        Assert.Equal(
            403,
            Files().Write("../" + sibling, "x", FileEncoding.Text).Error!.Code
        );
    }

    [Fact]
    public void A_symlink_pointing_out_of_the_workspace_is_rejected()
    {
        var outside = Path.Combine(_dirs.Root, "outside");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "secret.txt"), "s");
        Directory.CreateSymbolicLink(
            Path.Combine(_dirs.Workspace, "link"),
            outside
        );
        Assert.Equal(
            403,
            Files()
                .Read("link/secret.txt", FileEncoding.Text, 0, null)
                .Error!.Code
        );
    }

    [Fact]
    public void Missing_files_and_directories_give_clear_errors()
    {
        var files = Files();
        Directory.CreateDirectory(Path.Combine(_dirs.Workspace, "dir"));
        Assert.Equal(
            404,
            files.Read("nope.txt", FileEncoding.Text, 0, null).Error!.Code
        );
        Assert.Equal(
            "Cannot read a directory",
            files.Read("dir", FileEncoding.Text, 0, null).Error!.Message
        );
        Assert.Equal(
            "Cannot delete a directory",
            files.Delete("dir").Error!.Message
        );
    }

    [Fact]
    public void Delete_removes_the_file()
    {
        var files = Files();
        files.Write("gone.txt", "x", FileEncoding.Text);
        Assert.True(files.Delete("gone.txt").IsSuccess);
        Assert.False(File.Exists(Path.Combine(_dirs.Workspace, "gone.txt")));
    }
}
