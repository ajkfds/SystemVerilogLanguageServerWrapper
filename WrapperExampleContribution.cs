using System;
using System.Collections.Generic;
using System.Text;
using SystemVerilogCore.Documents;
using SystemVerilogCore.Menus;
using SystemVerilogCore.Snippets;
using SystemVerilogCore.Ui;

namespace SystemVerilogLanguageServerWrapper;

/// <summary>
/// <b>The worked example</b> of adding behaviour from the wrapper: one hierarchy
/// menu row and one snippet, both written in C# instead of declared in
/// <c>wrapper.settings.yaml</c>.
///
/// <para>
/// <b>Why an example exists at all.</b> The settings file can only describe
/// rows that name one of the server's existing actions, and snippets that are
/// literal text. Anything that has to <b>decide</b> something (read the parse
/// result, compute a name, ask the user) needs code - and the difference between
/// "a settings row" and "a row the host runs" is not obvious from the two APIs.
/// This class is that difference, compiled and covered by tests, so a user can
/// copy it instead of reverse-engineering <see cref="IMenuContribution"/>.
/// </para>
///
/// <para>
/// <b>It is off by default.</b> Registering example rows unconditionally would
/// break the wrapper's central promise ("an empty settings file behaves exactly
/// like the server"), so the rows only appear when
/// <c>examples: { enabled: true }</c> is set. Nothing else in the wrapper depends
/// on this class.
/// </para>
///
/// <para>
/// <b>What it demonstrates, concretely.</b>
/// </para>
/// <list type="number">
/// <item>
/// <b>A menu row</b> (<see cref="ModuleSummaryMenuId"/>): it reports how many
/// building blocks the node's file declares and how many instances each one
/// contains. The label, the target kinds and the ordering are plain data; the
/// <b>text</b> is computed from the parse result, which is the part a settings
/// file cannot express.
/// </item>
/// <item>
/// <b>A snippet</b> (<see cref="PortListSnippetName"/>): it inserts one
/// <c>.port(  )</c> line per port of the instantiated module - a list that only
/// exists in the parse tree. A literal settings snippet could not produce it.
/// </item>
/// </list>
///
/// <para>
/// <b>How a host plugs it in.</b> The rows are registered into the catalogs at
/// startup (see <see cref="RegisterRows"/>) and the two questions the server
/// cannot answer - "is this row available" and "run it" - are answered by
/// <see cref="GetDisabledReason"/> / <see cref="Invoke"/> /
/// <see cref="BuildSnippet"/>. That is exactly what
/// <see cref="IMenuContribution"/> exists for, and the wrapper's
/// <see cref="WrapperMenuContribution"/> forwards to it.
/// </para>
/// </summary>
public static class WrapperExampleContribution
{
    /// <summary>Id of the example menu row.</summary>
    /// <remarks>
    /// The id crosses the LSP boundary (the client sends it back to run the row),
    /// so it must not change once published. Prefixing it with the wrapper's name
    /// keeps it from colliding with a row a plugin adds.
    /// </remarks>
    public const string ModuleSummaryMenuId = "wrapperExample.moduleSummary";

    /// <summary>Id of the example snippet (the <c>kind</c> sent to <c>rtl/snippet</c>).</summary>
    public const string PortListSnippetName = "wrapperExample.portList";

    /// <summary>
    /// Registers the example rows into the catalogs the server serves.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Two flags matter here and are easy to get wrong:
    /// </para>
    /// <list type="bullet">
    /// <item>
    /// <see cref="HierarchyMenuCatalog.Entry.ContributedByHost"/> tells the
    /// server "the host runs this one". Without it the server would try to run
    /// the row itself and report <c>no handler for menu entry</c>.
    /// </item>
    /// <item>
    /// <see cref="HierarchyMenuCatalog.Entry.Hosts"/> limits the row to the hosts
    /// that can actually run it. This one is VS Code only, because the wrapper is
    /// the VS Code binary; the desktop editor has no wrapper to contribute it.
    /// </item>
    /// </list>
    /// <para>
    /// Registering is idempotent (<see cref="HierarchyMenuCatalog.Register"/>
    /// replaces the row with the same id), so a reload cannot duplicate it.
    /// </para>
    /// </remarks>
    public static void RegisterRows()
    {
        HierarchyMenuCatalog.Register(
            new HierarchyMenuCatalog.Entry
            {
                Id = ModuleSummaryMenuId,
                Label = "Module Summary (example)",
                Detail = "count the building blocks and instances of the node's file",
                // Both node kinds that carry a parse result: a file lists its own
                // blocks, an instance lists the block it was parsed as.
                Targets = HierarchyMenuCatalog.AppliesTo.File | HierarchyMenuCatalog.AppliesTo.Instance,
                Hosts = HierarchyMenuCatalog.Hosts.VsCode,
                // No ActionKind: this row has no built-in meaning. The server
                // hands it to the host because of ContributedByHost below.
                Action = HierarchyMenuCatalog.ActionKind.None,
                Group = 70,
                VsCodeIcon = "$(symbol-structure)",
                ContributedByHost = true,
            });

        ToolMenuCatalog.Register(
            new ToolMenuCatalog.Entry
            {
                Id = PortListSnippetName,
                Label = "Insert Port List (example)",
                Detail = "one named connection per port of the instantiated module",
                Hosts = HierarchyMenuCatalog.Hosts.VsCode,
                ContributedByHost = true,
            });
    }

    /// <summary>Removes the example rows again (used by the tests).</summary>
    public static void UnregisterRows()
    {
        HierarchyMenuCatalog.Unregister(ModuleSummaryMenuId);
        ToolMenuCatalog.Unregister(PortListSnippetName);
    }

    /// <summary>
    /// Answers whether the example menu row can run for a node, or null when it
    /// can.
    /// </summary>
    /// <remarks>
    /// This is asked while the menu is <b>built</b>, before anything runs, so the
    /// row is greyed out with a reason instead of failing on click. Returning null
    /// for an id that is not ours is the contract that lets the server keep its
    /// own rows.
    /// </remarks>
    public static string? GetDisabledReason(string id, NavigateNodeMenuContext context)
    {
        if (!string.Equals(id, ModuleSummaryMenuId, StringComparison.Ordinal)) return null;

        if (context.File == null) return "the file could not be resolved";

        SystemVerilogCore.Verilog.ParsedDocument? parsed =
            context.File.VerilogParsedResult as SystemVerilogCore.Verilog.ParsedDocument;
        if (parsed?.Root == null) return "the file has not been parsed yet";

        return null;
    }

    /// <summary>
    /// Runs the example menu row, or null when the id is not ours.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The result type is the same one the built-in rows return
    /// (<see cref="NavigateNodeMenuBuilder.InvokeResult"/>), so the client needs
    /// no special case: it receives text and shows it, exactly as it does for
    /// "Simulation Setup".
    /// </para>
    /// <para>
    /// Returning null means "not mine", and the server then runs its own handling
    /// - a host can add rows, never redefine them.
    /// </para>
    /// </remarks>
    public static NavigateNodeMenuBuilder.InvokeResult? Invoke(
        string id,
        NavigateNodeMenuContext context,
        string? argument)
    {
        if (!string.Equals(id, ModuleSummaryMenuId, StringComparison.Ordinal)) return null;

        NavigateNodeMenuBuilder.InvokeResult result = new()
        {
            Title = "Module Summary",
        };

        SystemVerilogCore.Verilog.ParsedDocument? parsed =
            context.File?.VerilogParsedResult as SystemVerilogCore.Verilog.ParsedDocument;
        if (parsed?.Root == null)
        {
            result.Message = "the file has not been parsed yet";
            return result;
        }

        StringBuilder sb = new();
        sb.Append("file: ").Append(context.WorkspaceRelativePath ?? context.NodeLabel ?? "").Append('\n');
        sb.Append("errors: ").Append(parsed.ErrorCount)
          .Append("  warnings: ").Append(parsed.WarningCount).Append('\n');
        sb.Append('\n');

        int blockCount = 0;
        int instanceCount = 0;
        foreach (SystemVerilogCore.Verilog.BuildingBlocks.BuildingBlock block
                 in parsed.Root.BuildingBlocks.Values)
        {
            blockCount++;
            int instances = block.GetBuildingBlockInstantiations().Count;
            instanceCount += instances;
            sb.Append("  ").Append(block.Name)
              .Append("  (").Append(instances).Append(" instance(s))")
              .Append('\n');
        }

        sb.Append('\n')
          .Append("building blocks: ").Append(blockCount)
          .Append("  instances: ").Append(instanceCount).Append('\n');

        result.Text = sb.ToString();
        return result;
    }

    /// <summary>
    /// Builds the example snippet, or null when <paramref name="name"/> is not
    /// ours.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This is the "compute the text" case: the port list only exists in the parse
    /// tree, so the snippet cannot be a literal in a settings file. Everything it
    /// returns is the same
    /// <see cref="SnippetProvider.SnippetResult"/> the built-in snippets return,
    /// so the client inserts it with the same code path.
    /// </para>
    /// <para>
    /// The text is built with <see cref="SnippetTemplate"/>, so the VS Code tab
    /// stops and the desktop editor's field list come from one definition and the
    /// two hosts cannot insert different text.
    /// </para>
    /// </remarks>
    public static SnippetProvider.SnippetResult? BuildSnippet(
        IVerilogSourceFile file,
        SystemVerilogCore.Verilog.ParsedDocument parsedDocument,
        int index,
        string name,
        string? argument,
        int selectionStart,
        int selectionEnd)
    {
        if (!string.Equals(name, PortListSnippetName, StringComparison.Ordinal)) return null;

        SnippetProvider.SnippetResult result = new();

        SystemVerilogCore.Verilog.Items.ModuleInstantiation? instantiation =
            SnippetBuilder.FindInstantiationAt(parsedDocument, index);
        if (instantiation == null)
        {
            result.Message = "the caret is not inside a module instantiation";
            return result;
        }

        SystemVerilogCore.Verilog.BuildingBlocks.Module? module =
            instantiation.GetInstancedBuildingBlock() as SystemVerilogCore.Verilog.BuildingBlocks.Module;
        if (module == null)
        {
            result.Message = "the instantiated module could not be resolved";
            return result;
        }

        string indent = SnippetBuilder.GetIndent(parsedDocument, index);
        SnippetTemplate template = new();

        bool first = true;
        foreach (SystemVerilogCore.Verilog.DataObjects.Port port in module.Ports.Values)
        {
            if (!first) template.AppendText(",\n");
            template.AppendText(indent + "\t." + port.Name + "\t( ");
            // A blank tab stop per port: the user fills each one in, exactly like
            // the built-in "Insert Module Instance" tool. The port name is the
            // field's logical name, which is what the desktop editor shows.
            template.AddField(port.Name, string.Empty);
            template.AppendText(" )");
            first = false;
        }

        if (first)
        {
            result.Message = "the instantiated module has no ports";
            return result;
        }

        List<SnippetField> fields = new();
        string plainText = template.ToPlainText(fields);

        result.Snippets.Add(new SnippetProvider.SnippetEntry
        {
            Label = "port list",
            Detail = module.Ports.Count + " port(s)",
            Kind = SnippetProvider.SnippetKind.Insert,
            Start = index,
            End = index,
            SnippetText = template.ToVscodeSnippet(),
            PlainText = plainText,
            Fields = fields,
        });
        return result;
    }
}
