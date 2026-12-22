using System;
using System.Collections.Generic;

namespace SystemVerilogLanguageServerWrapper;

/// <summary>
/// What a user can configure about the wrapper, read from
/// <c>wrapper.settings.yaml</c>.
///
/// <para>
/// <b>Why a settings file and not code.</b> The point of the wrapper is that a
/// user can change how the language server behaves <b>without touching the
/// server</b> - and, for the common cases, without recompiling anything. Those
/// cases are all declarative: a tuning number and a list of menu rows. Anything
/// that needs real logic stays in C# (see <see cref="WrapperMenuContribution"/>
/// and <see cref="WrapperExampleContribution"/>), which keeps this file a plain
/// data shape that can be validated and printed.
/// </para>
///
/// <para>
/// <b>Every value has a default.</b> A missing file, a missing section or a
/// broken file leaves the wrapper running with the server's own defaults: a
/// settings mistake must never be the reason the language server does not
/// start.
/// </para>
/// </summary>
public sealed class WrapperSettings
{
    /// <summary>Name of the settings file the loader looks for.</summary>
    public const string FileName = "wrapper.settings.yaml";

    /// <summary>Environment variable that points at a settings file explicitly.</summary>
    public const string EnvironmentVariable = "SVLSP_WRAPPER_SETTINGS";

    /// <summary>Server tuning.</summary>
    public WrapperServerSection Server { get; set; } = new WrapperServerSection();

    /// <summary>Extra rows for the hierarchy node menu.</summary>
    public WrapperMenuSection Menu { get; set; } = new WrapperMenuSection();

    /// <summary>Extra rows for the tool menu (the Shift+Space list).</summary>
    public WrapperToolsSection Tools { get; set; } = new WrapperToolsSection();

    /// <summary>Extra snippets the server does not define.</summary>
    public WrapperSnippetsSection Snippets { get; set; } = new WrapperSnippetsSection();

    /// <summary>
    /// The worked examples of adding behaviour in C# (see
    /// <see cref="WrapperExampleContribution"/>). Off by default, because a
    /// settings file that changes nothing must leave the server's menus exactly
    /// as they are - an example row that always shows up would break that.
    /// </summary>
    public WrapperExamplesSection Examples { get; set; } = new WrapperExamplesSection();

    /// <summary>
    /// Parser settings the wrapper adds to every project it configures.
    /// </summary>
    public WrapperProjectSettingsSection ProjectSettings { get; set; } =
        new WrapperProjectSettingsSection();

    /// <summary>Where the settings were read from, for the log.</summary>
    public string? SourcePath { get; set; }
}

/// <summary>
/// The <c>projectSettings:</c> section: what the wrapper adds to each project's
/// parser settings.
/// </summary>
/// <remarks>
/// <b>Declarative where possible.</b> An annotation delimiter and a system task
/// NAME are data, so they live here. A system task PARSER is code and cannot be
/// expressed in YAML; that one is added in C# (see
/// <see cref="WrapperProjectSettingsContribution"/>). Same split as
/// <c>snippets</c> and <c>menu</c>.
/// </remarks>
public sealed class WrapperProjectSettingsSection
{
    /// <summary>The <c>annotation:</c> subsection.</summary>
    public WrapperAnnotationSection Annotation { get; set; } = new WrapperAnnotationSection();

    /// <summary>
    /// System task names to accept, in addition to the standard catalogue.
    /// </summary>
    /// <remarks>
    /// A name here is accepted as a statement with no extra parsing - the same
    /// meaning a <c>null</c> parser has in the catalogue. A task that needs real
    /// parsing is added in C#.
    /// </remarks>
    public List<string> SystemTasks { get; set; } = new List<string>();
}

/// <summary>The <c>projectSettings.annotation:</c> subsection.</summary>
public sealed class WrapperAnnotationSection
{
    /// <summary>
    /// Separator between an annotation key and its value
    /// (<c>@sync:CLK_I</c> -&gt; <c>":"</c>). Null keeps the server's default.
    /// </summary>
    public string? KeyValueDelimiter { get; set; }

    /// <summary>
    /// Separator between annotation entries (<c>@sync:a,b</c> -&gt; <c>","</c>).
    /// Null keeps the server's default.
    /// </summary>
    public string? Separator { get; set; }
}

/// <summary>The <c>examples:</c> section.</summary>
public sealed class WrapperExamplesSection
{
    /// <summary>
    /// Registers the example menu row and the example snippet from
    /// <see cref="WrapperExampleContribution"/>.
    /// </summary>
    /// <remarks>
    /// This is how a user sees the shape of a host-contributed row without
    /// writing any C#: turn it on, look at the menu, then copy the code. It is
    /// off by default so an otherwise empty settings file behaves exactly like
    /// the bare server.
    /// </remarks>
    public bool Enabled { get; set; }
}

/// <summary>The <c>snippets:</c> section.</summary>
public sealed class WrapperSnippetsSection
{
    /// <summary>Rows to add, in file order.</summary>
    public List<WrapperSnippetEntry> Entries { get; set; } = new List<WrapperSnippetEntry>();
}

/// <summary>
/// One snippet the wrapper adds: a literal template the server inserts at the
/// caret.
/// </summary>
/// <remarks>
/// <para>
/// This is the declarative case, and it covers the common need ("insert this
/// boilerplate"). The template is <b>VS Code snippet text</b>: <c>${1:name}</c>
/// is a tab stop with a default, <c>${1}</c> a blank one and <c>${1|a,b|}</c> a
/// choice. The same text is rendered as plain text for hosts that cannot insert
/// a snippet, so the desktop editor and VS Code insert identical content.
/// </para>
/// <para>
/// A snippet that has to <b>compute</b> its text (walk the parse tree, derive
/// names) cannot be expressed here; that one is added in C# - see
/// <see cref="WrapperExampleContribution"/>.
/// </para>
/// </remarks>
public sealed class WrapperSnippetEntry
{
    /// <summary>
    /// Stable id. It is the <c>kind</c> the client sends back to
    /// <c>rtl/snippet</c>, so it must not change once published.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Human readable name (picker label).</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>One line explaining what the snippet inserts.</summary>
    public string Detail { get; set; } = string.Empty;

    /// <summary>
    /// The text to insert, as VS Code snippet text (<c>${1:name}</c> tab stops).
    /// Newlines are written literally in YAML (<c>|</c> / <c>&gt;</c> blocks).
    /// </summary>
    public string Template { get; set; } = string.Empty;

    /// <summary>
    /// Hosts that offer the snippet: <c>desktop</c> / <c>vscode</c> /
    /// <c>both</c>. Null means <c>both</c>: a snippet is text, so both hosts can
    /// insert it.
    /// </summary>
    public string? Hosts { get; set; }
}

/// <summary>The <c>server:</c> section.</summary>
public sealed class WrapperServerSection
{
    /// <summary>
    /// How many workspace files are parsed eagerly at <c>initialize</c>. Null
    /// keeps the server's default (200).
    /// </summary>
    /// <remarks>
    /// The single most useful knob on a big checkout: the default keeps
    /// <c>initialize</c> fast by parsing the rest in the background, and a
    /// project that wants a complete first render can raise it at the cost of a
    /// slower start.
    /// </remarks>
    public int? MaxEagerParseFiles { get; set; }

    /// <summary>
    /// Whether clicking a hierarchy node also fills in the levels BELOW it in
    /// the background. Null keeps the server's default (on).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The level the user actually clicked always comes back with the click, so
    /// this only controls the speculative part. On (the default) makes the
    /// SECOND click cheap - expanding a grandchild costs nothing because the
    /// background walk already parsed it. Off leaves every level to be parsed
    /// when it is expanded: slower, but no background work competes with the
    /// editor at all.
    /// </para>
    /// <para>
    /// Turning it off is the right choice on a very large design where the
    /// background parse would keep a core busy for a long time after a click,
    /// or when a reproducible parse order matters (the tests do the same thing
    /// programmatically, see <c>BackgroundHierarchyWalkEnabled</c>).
    /// </para>
    /// </remarks>
    public bool? BackgroundHierarchyWalk { get; set; }

    /// <summary>
    /// Name the server reports in <c>serverInfo</c>. Null keeps the server's own
    /// name; a wrapper usually sets it so the client log shows which binary is
    /// answering.
    /// </summary>
    public string? Name { get; set; }
}

/// <summary>The <c>menu:</c> section (hierarchy node menu).</summary>
public sealed class WrapperMenuSection
{
    /// <summary>Rows to add, in file order.</summary>
    public List<WrapperMenuEntry> Entries { get; set; } = new List<WrapperMenuEntry>();
}

/// <summary>One hierarchy node menu row.</summary>
public sealed class WrapperMenuEntry
{
    /// <summary>
    /// Stable id. It crosses the LSP boundary (the client sends it back to run
    /// the row), so it must not change once published.
    /// </summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Menu label.</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>One line explaining what the row does.</summary>
    public string Detail { get; set; } = string.Empty;

    /// <summary>
    /// Id of the grouping row to add the entry under, or null for the top
    /// level. An unknown id adds it at the top level rather than dropping it.
    /// </summary>
    public string? Parent { get; set; }

    /// <summary>
    /// Node kinds the row applies to: <c>project</c> / <c>folder</c> /
    /// <c>file</c> / <c>instance</c> / <c>header</c> / <c>package</c>.
    /// Null or empty means "the kinds VS Code shows" (folder / file /
    /// instance), which is the only sensible default for a row a wrapper adds
    /// on behalf of the extension.
    /// </summary>
    public List<string>? Targets { get; set; }

    /// <summary>
    /// Hosts that offer the row: <c>desktop</c> / <c>vscode</c> / <c>both</c>.
    /// Null means <c>both</c>.
    /// </summary>
    public string? Hosts { get; set; }

    /// <summary>
    /// What running the row does. Must be one of the actions the server already
    /// implements (<c>showText</c> / <c>copyPath</c> / <c>copyInstancePath</c> /
    /// <c>revealInOS</c> / <c>showProperty</c> / <c>createFolder</c> /
    /// <c>createFile</c> / <c>createSourceFile</c> / <c>deleteNode</c>).
    /// </summary>
    /// <remarks>
    /// Restricting this to the server's own action kinds is deliberate: those
    /// are the operations both hosts already know how to perform, so a settings
    /// file can never ask the extension to run something it cannot. A row that
    /// needs new behaviour is added in C# instead (see
    /// <see cref="WrapperExampleContribution"/> for a worked example).
    /// </remarks>
    public string? Action { get; set; }

    /// <summary>Free-form argument for the action (a source-file template id).</summary>
    public string? Argument { get; set; }

    /// <summary>Ordering group (lower sorts first). Null means 50.</summary>
    public int? Group { get; set; }

    /// <summary>
    /// Icon the VS Code client can draw: an icon name under the extension's
    /// <c>icons/</c> folder, or a <c>$(...)</c> codicon.
    /// </summary>
    /// <remarks>
    /// Named <c>icon</c> rather than <c>vsCodeIcon</c> on purpose. The YAML
    /// convention lower-cases only the first letter, so a property called
    /// <c>VsCodeIcon</c> would have to be written <c>vsCodeIcon</c> - and
    /// because unknown keys are ignored (a newer file must not be rejected by an
    /// older wrapper), writing <c>vscodeIcon</c> instead would be accepted and
    /// silently do nothing.
    /// </remarks>
    public string? Icon { get; set; }
}

/// <summary>The <c>tools:</c> section (the Shift+Space tool menu).</summary>
public sealed class WrapperToolsSection
{
    /// <summary>Rows to add, in file order.</summary>
    public List<WrapperToolEntry> Entries { get; set; } = new List<WrapperToolEntry>();
}

/// <summary>One tool menu row.</summary>
public sealed class WrapperToolEntry
{
    /// <summary>Stable id, sent back to run the row.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Menu label.</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>One line explaining what the tool does.</summary>
    public string Detail { get; set; } = string.Empty;

    /// <summary>
    /// Hosts that offer the row: <c>desktop</c> / <c>vscode</c> / <c>both</c>.
    /// Null means <c>vscode</c>: a wrapper contributes tools for the client it
    /// is running in, and the desktop editor has its own tool list compiled in.
    /// </summary>
    public string? Hosts { get; set; }

    /// <summary>
    /// The command the VS Code client runs for this row, or null when the row
    /// is answered by the wrapper's C# (<see cref="WrapperMenuContribution"/>).
    /// </summary>
    /// <remarks>
    /// A command id is the declarative case: the row only needs to name a VS
    /// Code command the extension already registered, so no C# is involved.
    /// </remarks>
    public string? Command { get; set; }
}
