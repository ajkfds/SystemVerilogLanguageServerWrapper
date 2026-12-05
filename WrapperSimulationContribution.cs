using System;
using System.Collections.Generic;
using SystemVerilogCore.Documents;
using SystemVerilogCore.Menus;

namespace SystemVerilogLanguageServerWrapper;

/// <summary>
/// The <b>Simulation</b> submenu the wrapper adds to the RTL Hierarchy node menu,
/// with its five rows as stubs.
///
/// <para>
/// <b>What is real and what is not.</b> The rows, their labels, their order and
/// the submenu they live in are real: they are registered into
/// <see cref="HierarchyMenuCatalog"/>, so <c>rtl/hierarchyMenu</c> serves them
/// and the generated <c>package.json</c> declares them - exactly like any other
/// row. Their <b>bodies are empty on purpose</b>: each
/// <see cref="RunSimulation"/> / <see cref="CreateFileList"/> / ... reports what
/// it would do and does nothing else. That makes the plumbing testable and lets
/// the user see the final menu shape before the simulation backend exists.
/// </para>
///
/// <para>
/// <b>Why the wrapper and not the server.</b> Running a simulator is a host
/// concern: the binary that ships with the extension knows where the tools are,
/// and a row that shells out to a simulator must not live in the data layer
/// (which the project's design rules keep free of host processes). Registering
/// the rows from the wrapper also keeps the server's own menu unchanged when the
/// wrapper is not used.
/// </para>
///
/// <para>
/// <b>The submenu is appended to the built-in "Simulation" group.</b> The server
/// already declares a <c>simulation</c> submenu (with "Simulation Setup"), so the
/// rows are registered under that id instead of creating a second flyout with the
/// same label. A client that nests by submenu id therefore shows one
/// "Simulation" flyout with the setup row plus these five.
/// </para>
/// </summary>
public static class WrapperSimulationContribution
{
    /// <summary>Id of the submenu the rows are added to.</summary>
    /// <remarks>
    /// The server's own <see cref="HierarchyMenuCatalog.MenuId.Simulation"/>. Not a
    /// new id: two flyouts labelled "Simulation" would be worse than a shared one.
    /// </remarks>
    public const string SubmenuId = HierarchyMenuCatalog.MenuId.Simulation;

    // ---- row ids -------------------------------------------------------
    // These cross the LSP boundary (the client sends the id back to run the row),
    // so they must not change once published. The prefix keeps them from
    // colliding with a row a plugin adds.

    /// <summary>Run the simulator on the node's file list.</summary>
    public const string RunSimulationId = "wrapperSimulation.run";

    /// <summary>Write the file list the simulator would compile.</summary>
    public const string CreateFileListId = "wrapperSimulation.createFileList";

    /// <summary>Open the waveform viewer for the last run.</summary>
    public const string ShowWaveViewId = "wrapperSimulation.showWaveView";

    /// <summary>Reveal the simulation output folder in the OS file manager.</summary>
    public const string OpenSimulationFolderId = "wrapperSimulation.openFolder";

    /// <summary>Open a terminal whose working directory is the simulation folder.</summary>
    public const string TerminalOnSimulationFolderId = "wrapperSimulation.terminal";

    /// <summary>
    /// Registers the submenu's rows. Idempotent: re-registering the same id
    /// replaces the row in place, so a reload cannot duplicate the menu.
    /// </summary>
    public static void RegisterRows()
    {
        // The rows target the same node kinds the built-in setup row does: a file
        // or an instance is what has a simulation to run.
        const HierarchyMenuCatalog.AppliesTo targets =
            HierarchyMenuCatalog.AppliesTo.File | HierarchyMenuCatalog.AppliesTo.Instance;

        HierarchyMenuCatalog.Register(
            new HierarchyMenuCatalog.Entry
            {
                Id = RunSimulationId,
                Label = "Run Simulation",
                Detail = "compile and run the node's file list (stub)",
                Targets = targets,
                Hosts = HierarchyMenuCatalog.Hosts.VsCode,
                // No built-in meaning: the host runs it because of
                // ContributedByHost below.
                Action = HierarchyMenuCatalog.ActionKind.None,
                // The built-in "Simulation Setup" row is group 10, so the stub
                // rows start at 20 and it stays first (it is the row that shows
                // what would be compiled).
                Group = 20,
                VsCodeIcon = "$(play)",
                ContributedByHost = true,
            },
            SubmenuId);

        HierarchyMenuCatalog.Register(
            new HierarchyMenuCatalog.Entry
            {
                Id = CreateFileListId,
                Label = "Create FileList",
                Detail = "write the file list the simulator would compile (stub)",
                Targets = targets,
                Hosts = HierarchyMenuCatalog.Hosts.VsCode,
                Action = HierarchyMenuCatalog.ActionKind.None,
                Group = 30,
                VsCodeIcon = "$(list-ordered)",
                ContributedByHost = true,
            },
            SubmenuId);

        HierarchyMenuCatalog.Register(
            new HierarchyMenuCatalog.Entry
            {
                Id = ShowWaveViewId,
                Label = "Show WaveView",
                Detail = "open the waveform viewer (stub)",
                Targets = targets,
                Hosts = HierarchyMenuCatalog.Hosts.VsCode,
                Action = HierarchyMenuCatalog.ActionKind.None,
                Group = 40,
                VsCodeIcon = "$(graph)",
                ContributedByHost = true,
            },
            SubmenuId);

        HierarchyMenuCatalog.Register(
            new HierarchyMenuCatalog.Entry
            {
                Id = OpenSimulationFolderId,
                Label = "Open Simulation Folder",
                Detail = "reveal the simulation output folder (stub)",
                Targets = targets,
                Hosts = HierarchyMenuCatalog.Hosts.VsCode,
                Action = HierarchyMenuCatalog.ActionKind.None,
                Group = 50,
                VsCodeIcon = "$(folder-opened)",
                ContributedByHost = true,
            },
            SubmenuId);

        HierarchyMenuCatalog.Register(
            new HierarchyMenuCatalog.Entry
            {
                Id = TerminalOnSimulationFolderId,
                Label = "Terminal on Simulation Folder",
                Detail = "open a terminal in the simulation folder (stub)",
                Targets = targets,
                Hosts = HierarchyMenuCatalog.Hosts.VsCode,
                Action = HierarchyMenuCatalog.ActionKind.None,
                Group = 60,
                VsCodeIcon = "$(terminal)",
                ContributedByHost = true,
            },
            SubmenuId);
    }

    /// <summary>Removes the rows again (used by the tests).</summary>
    public static void UnregisterRows()
    {
        HierarchyMenuCatalog.Unregister(RunSimulationId);
        HierarchyMenuCatalog.Unregister(CreateFileListId);
        HierarchyMenuCatalog.Unregister(ShowWaveViewId);
        HierarchyMenuCatalog.Unregister(OpenSimulationFolderId);
        HierarchyMenuCatalog.Unregister(TerminalOnSimulationFolderId);
    }

    /// <summary>
    /// Every row id this contribution owns, in menu order. Used by the tests and
    /// by <see cref="GetDisabledReason"/> / <see cref="Invoke"/> to answer "is this
    /// one of mine" without a long switch.
    /// </summary>
    public static IReadOnlyList<string> RowIds { get; } = new[]
    {
        RunSimulationId,
        CreateFileListId,
        ShowWaveViewId,
        OpenSimulationFolderId,
        TerminalOnSimulationFolderId,
    };

    /// <summary>
    /// Answers whether one of the rows can run for a node, or null when it can.
    /// </summary>
    /// <remarks>
    /// The stubs are always runnable: they do not touch a simulator, so there is
    /// nothing that could make them unavailable. Returning null for an id that is
    /// not ours is the contract that lets the server keep its own rows.
    /// </remarks>
    public static string? GetDisabledReason(string id, NavigateNodeMenuContext context)
    {
        if (!RowIds.Contains(id)) return null;
        return null;
    }

    /// <summary>
    /// Runs one of the stub rows, or null when the id is not ours.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every branch returns the same shape the built-in rows return
    /// (<see cref="NavigateNodeMenuBuilder.InvokeResult"/>), so the client shows
    /// the answer with no special case: it opens the returned text in a read-only
    /// document.
    /// </para>
    /// <para>
    /// The bodies are intentionally empty of real work. Each one reports what it
    /// will do and where it will do it, which is what makes the menu testable
    /// before the simulator integration exists.
    /// </para>
    /// </remarks>
    public static NavigateNodeMenuBuilder.InvokeResult? Invoke(
        string id,
        NavigateNodeMenuContext context,
        string? argument)
    {
        if (!RowIds.Contains(id)) return null;

        NavigateNodeMenuBuilder.InvokeResult result = new()
        {
            Title = HierarchyMenuCatalog.Find(id)?.Label ?? id,
        };

        string target = DescribeTarget(context);

        switch (id)
        {
            case RunSimulationId:
                RunSimulation(context);
                result.Text = "Run Simulation (stub)\n\n" + target;
                break;

            case CreateFileListId:
                CreateFileList(context);
                result.Text = "Create FileList (stub)\n\n" + target;
                break;

            case ShowWaveViewId:
                ShowWaveView(context);
                result.Text = "Show WaveView (stub)\n\n" + target;
                break;

            case OpenSimulationFolderId:
                OpenSimulationFolder(context);
                result.Text = "Open Simulation Folder (stub)\n\n" + target;
                break;

            case TerminalOnSimulationFolderId:
                TerminalOnSimulationFolder(context);
                result.Text = "Terminal on Simulation Folder (stub)\n\n" + target;
                break;

            default:
                return null;
        }

        return result;
    }

    // ------------------------------------------------------------------
    // the stub bodies
    // ------------------------------------------------------------------
    //
    // Each one is the place the real implementation goes. They are separate
    // methods (rather than inline strings in Invoke) so the shape of the work is
    // already laid out: read the node's context, resolve the simulation folder,
    // then drive the simulator / the viewer / the terminal.

    /// <summary>
    /// Runs the simulator on the node's file list.
    /// </summary>
    /// <remarks>
    /// <b>Stub.</b> The real implementation collects the file list (the same one
    /// "Simulation Setup" prints, via
    /// <see cref="SystemVerilogCore.Data.SimulationSetup"/>), writes it next to
    /// the node and starts the simulator with the project's command line.
    /// </remarks>
    private static void RunSimulation(NavigateNodeMenuContext context)
    {
        // Intentionally empty: see the remarks. Nothing is started yet.
    }

    /// <summary>
    /// Writes the file list the simulator would compile.
    /// </summary>
    /// <remarks>
    /// <b>Stub.</b> The real implementation writes the collected file list into
    /// the simulation folder (the client performs the write, because the server
    /// must not touch the file system - see <c>ClientOperation</c>).
    /// </remarks>
    private static void CreateFileList(NavigateNodeMenuContext context)
    {
        // Intentionally empty: see the remarks.
    }

    /// <summary>
    /// Opens the waveform viewer for the last run.
    /// </summary>
    /// <remarks>
    /// <b>Stub.</b> The real implementation launches the viewer the project
    /// configures (GTKWave / Verdi / ...) on the waveform file the last run
    /// produced.
    /// </remarks>
    private static void ShowWaveView(NavigateNodeMenuContext context)
    {
        // Intentionally empty: see the remarks.
    }

    /// <summary>
    /// Reveals the simulation output folder.
    /// </summary>
    /// <remarks>
    /// <b>Stub.</b> The real implementation returns a <c>reveal</c> client
    /// operation for the simulation folder, so the host reveals it with its own
    /// file-system API.
    /// </remarks>
    private static void OpenSimulationFolder(NavigateNodeMenuContext context)
    {
        // Intentionally empty: see the remarks.
    }

    /// <summary>
    /// Opens a terminal whose working directory is the simulation folder.
    /// </summary>
    /// <remarks>
    /// <b>Stub.</b> The real implementation asks the client to open a terminal
    /// (a VS Code command the wrapper cannot run itself), which is why this row
    /// is only offered to that host.
    /// </remarks>
    private static void TerminalOnSimulationFolder(NavigateNodeMenuContext context)
    {
        // Intentionally empty: see the remarks.
    }

    /// <summary>
    /// The node the row was run for, as one line. Kept in the stub output so the
    /// user can see the menu is wired to the right node before anything runs.
    /// </summary>
    private static string DescribeTarget(NavigateNodeMenuContext context)
    {
        List<string> lines = new();
        lines.Add("node: " + (context.NodeLabel ?? "(none)"));
        if (!string.IsNullOrEmpty(context.InstancePath))
        {
            lines.Add("instance path: " + context.InstancePath);
        }
        if (!string.IsNullOrEmpty(context.WorkspaceRelativePath))
        {
            lines.Add("path: " + context.WorkspaceRelativePath);
        }
        if (!string.IsNullOrEmpty(context.FsPath))
        {
            lines.Add("file: " + context.FsPath);
        }
        if (!string.IsNullOrEmpty(context.DirPath))
        {
            lines.Add("folder: " + context.DirPath);
        }
        lines.Add(string.Empty);
        lines.Add("This row is a stub: no simulator has been started.");
        return string.Join("\n", lines);
    }
}
