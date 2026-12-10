using ForPost.Containers;

namespace ForPost.Tests;

public sealed class ContainerInspectorTests
{
    [Fact]
    public void Parses_the_inspect_template_line()
    {
        var view = ContainerInspector.ParseInspectLine(
            "/librechat\tghcr.io/x:latest\trunning\thealthy\t2\t0"
                + "\t2026-11-30T10:00:00Z\t0001-01-01T00:00:00Z"
        )!;
        Assert.Equal(
            ("librechat", "running", "healthy", 2, 0),
            (
                view.Name,
                view.State,
                view.Health,
                view.RestartCount,
                view.ExitCode
            )
        );
    }

    [Fact]
    public void Ignores_malformed_lines() =>
        Assert.Null(ContainerInspector.ParseInspectLine("only\tthree\tfields"));

    [Fact]
    public void The_template_never_touches_environment_variables() =>
        Assert.DoesNotContain("Env", ContainerInspector.InspectTemplate);

    [Fact]
    public void Error_lines_match_whole_words_case_insensitively()
    {
        var errors = ContainerInspector.ErrorLines(
            "ok line\nERROR: db down\nterror is fine"
                + "\nUnhandled Exception at\nPANIC now"
        );
        Assert.Equal(
            ["ERROR: db down", "Unhandled Exception at", "PANIC now"],
            errors
        );
    }

    [Fact]
    public void Clean_strips_colour_codes_redacts_and_cuts_long_lines()
    {
        Assert.Equal(
            "error: x-api-key: ***REDACTED***",
            ContainerInspector.Clean(
                "\u001b[31merror\u001b[39m: x-api-key: abc"
            )
        );
        Assert.EndsWith(
            "...",
            ContainerInspector.Clean("error " + new string('a', 400))
        );
    }

    [Fact]
    public void Summary_counts_the_problems()
    {
        ContainerView View(
            string state,
            string health,
            int restarts,
            int exit,
            int errors
        ) => new("c", "img", state, health, restarts, exit, "", "", errors, []);

        var summary = ContainerInspector.Summarize(
            [
                View("running", "healthy", 0, 0, 0),
                View("running", "unhealthy", 3, 0, 2),
                View("exited", "none", 0, 1, 0),
                View("exited", "none", 0, 0, 0),
            ]
        );
        Assert.Equal(new ContainerSummary(4, 2, 1, 1, 1, 1), summary);
    }
}
