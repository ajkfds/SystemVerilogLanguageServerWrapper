# SystemVerilogLanguageServerWrapper

The binary the VS Code extension spawns. It **configures and extends**
[`SystemVerilogLanguageServer`](../SystemVerilogLanguageServer) without the
server having to know about it.

## Why a wrapper

The server was a self-contained executable: its CLI, message loop and tunables
were private to `Program.cs`, so the only way to change anything was to edit the
server. The wrapper sits in front of it and:

1. reads `wrapper.settings.yaml`,
2. applies the server tuning it finds,
3. registers the menu / tool rows the user defined,
4. runs the server's own LSP loop **in this process**.

The protocol on stdin/stdout is unchanged, so the extension's transport, the
webviews and the tree provider need no knowledge of it.

### Why in-process, not a proxy

A proxy would forward JSON and rewrite the answers. That fails on the two things
that matter:

- **Availability.** A menu row's enabled state comes from the parsed node (does
  this file have a parse result, is there an instance path). A proxy only sees
  wire JSON, so it would have to guess.
- **`package.json` generation.** VS Code reads `contributes` once at load time
  and has no API to add a row at run time, so a C# row only reaches the native
  menu if it is written into the file. That writer is a delicate text splice
  (`HierarchyMenuManifest.WriteToPackageJson`); duplicating it in a proxy is how
  a wrapper's rows end up **silently absent** from the menu.

## Settings file

Search order (first existing file wins):

1. `--settings <path>`
2. the `SVLSP_WRAPPER_SETTINGS` environment variable
3. next to the wrapper executable
4. the per-user configuration directory:
   - Windows: `%APPDATA%\RtlEditor2\wrapper.settings.yaml`
   - elsewhere: `$XDG_CONFIG_HOME/RtlEditor2/…` or `~/.config/RtlEditor2/…`

The user directory is in the list because `<extension>/server/` is a publish
output - `update-server` empties it before every rebuild, so a settings file
placed there is deleted on the next update.

A missing, unreadable or malformed file leaves the server's own defaults in
place and prints one line to stderr. **A settings mistake never stops the server.**

```yaml
server:
  # Workspace files parsed eagerly at initialize (default 200). More makes the
  # first RTL Hierarchy render complete but delays startup.
  maxEagerParseFiles: 400
  # Fill in the levels BELOW a clicked hierarchy node in the background
  # (default true). The clicked level itself always comes back with the click;
  # this only controls the speculative work that makes the NEXT click free.
  backgroundHierarchyWalk: true
  # Name reported in the initialize result's serverInfo.
  name: SystemVerilogLanguageServer (RtlEditor2)

menu:
  entries:
    - id: myShowFiles           # stable: the client sends it back to run the row
      label: "Show Compile Files"
      detail: "list the files the simulator would compile"
      parent: simulation        # omit for a top-level row
      targets: [file, instance] # project|folder|file|instance|header|package
      hosts: both               # desktop|vscode|both
      action: showText          # see "Actions" below
      group: 30                 # ordering; lower sorts first
      icon: "$(list-unordered)" # a codicon, or a name under the extension's icons/

tools:
  entries:
    - id: myTool
      label: "My Tool"
      detail: "does something at the caret"
      hosts: vscode
      command: systemverilogLsp.snippet.autoFormat

snippets:
  entries:
    # A snippet whose text you write here (VS Code snippet syntax). It appears
    # in the tool menu and is inserted through rtl/snippet.
    - id: myHeader
      label: "Insert File Header"
      detail: "copyright header"
      hosts: both
      template: |
        // ${1:copyright} ${2:year}
        // ${3:description}

projectSettings:
  # What the wrapper adds to EVERY project's parser settings. The server's own
  # defaults are already in place when this runs, so leaving this out (or empty)
  # changes nothing.
  annotation:
    # Separator between an annotation key and its value (@sync:CLK_I).
    # Omit to keep ":".
    #keyValueDelimiter: "="
    # Separator between annotation entries (@sync:a,b).
    #separator: ";"
  # System tasks this simulator adds on top of the standard catalogue. A name
  # here is accepted with no extra parsing; a task that needs real parsing is
  # added in C# (see WrapperProjectSettingsContribution).
  systemTasks: []
    # - "$my_task"

examples:
  # Registers the worked example from WrapperExampleContribution (see below).
  enabled: true
```

`projectSettings` is the declarative half of the project-settings hook. A system
task **parser** is code, so it cannot be written here - the same split as
`snippets` (literal text) versus a C# snippet that computes its text. See
"How the wrapper uses Core / Server" below for the rules.

Print a commented starting point with:

```
SystemVerilogLanguageServerWrapper --write-sample-settings
```

### Actions

`action` must be one of the actions the server already implements. They are the
operations both hosts know how to perform, so a settings file can never ask the
client to run something it cannot:

`showText` · `copyPath` · `copyInstancePath` · `revealInOS` · `showProperty` ·
`createFolder` · `createFile` · `createSourceFile` · `deleteNode`

A row that needs **new behaviour** is added in C# (see `WrapperMenuContribution`),
not in the settings file.

### Adding a menu row from C# — the worked example

`WrapperExampleContribution` is a compiled, tested example of the two things a
settings file cannot express. Turn it on with `examples: { enabled: true }` and
look at the menu; the code is the documentation.

| Example | What it shows |
|---|---|
| `wrapperExample.moduleSummary` (menu row) | The label / targets / ordering are plain data; the **text is computed** from the parse result (building blocks and instance counts per file). |
| `wrapperExample.portList` (snippet) | The inserted text **cannot be a literal**: it is one `.port(  )` line per port of the instantiated module, which only exists in the parse tree. |

Two flags on the catalog entry are what make a host-run row work, and both are
easy to get wrong:

- `ContributedByHost = true` — tells the server "the host runs this one". Without
  it the server tries to run the row itself and reports
  `no handler for menu entry`.
- `Hosts = VsCode` — the row is only offered where it can actually run. The
  wrapper is the VS Code binary, so the desktop editor has no wrapper to
  contribute it.

The host answers three questions, which is exactly what
`IMenuContribution` exists for:

| Method | Question |
|---|---|
| `GetDisabledReason` | Can this row run for this node? (asked while the menu is **built**, so the row is greyed out instead of failing on click) |
| `Invoke` | Run it, and return the text / operation the client shows |
| `BuildSnippet` | Produce a snippet's text (the wrapper is asked only **after** the server's own snippets, so a contributed name can never redefine a built-in tool) |

Returning `null` from any of them means "not mine", and the server keeps its own
behaviour — a host can add rows, never redefine them.

`examples` is **off by default**: an otherwise empty settings file must still
behave exactly like the bare server, which is the wrapper's central promise.

### Adding a snippet from the settings file

A `snippets:` entry is literal text with tab stops, so no C# is involved:

```yaml
snippets:
  entries:
    - id: myHeader
      label: "Insert File Header"
      hosts: both
      template: |
        // ${1:copyright} ${2:year}
```

- `${1:default}` is a prefilled tab stop, `${1}` a blank one, `${1|a,b|}` a
  choice.
- The same template is rendered for the desktop editor with the defaults
  inlined, so both hosts insert identical content.
- The id is the `kind` sent to `rtl/snippet`, so it must not change once
  published.
- The entry also becomes a tool-menu row, so a user cannot add the snippet
  without a way to reach it.
- A snippet that must **compute** its text is added in C# (see above).

### Adding a form from C# — the form hook

A settings file can add a row that runs one of the server's **existing** actions.
A form (a screen with its own fields and buttons) needs code, so it is registered
through `LspServerOptions.FormFactory`:

```csharp
// Program.cs, before the LSP loop starts
LspServerOptions options = new()
{
    FormFactory = request => request.FormName == "myForm"
        ? new MyForm(request)          // an IUiController you write
        : null,                        // "not mine" — the server keeps its own forms
};
```

```csharp
// MyForm.cs — the request is passed in, so the form knows its target
internal sealed class MyForm : IUiController
{
    private readonly UiForm _form = new() { Title = "My Settings" };

    public MyForm(UiFormRequest request)
    {
        _form.Add(new UiInputItem
        {
            Id = "command",
            Label = "Command line",
            Value = request.Arguments.TryGetValue("commandLine", out string? seed) ? seed : "",
        });
    }

    public UiNode Build() => _form.Build();
    public UiActionResult Handle(UiEvent uiEvent) => _form.Handle(uiEvent);
}
```

The factory returns an **`IUiController`**, not a tree. That is the whole point:
the server registers your controller in the open-form session and routes
`rtl/ui/event` / `rtl/ui/close` to it exactly as it does its own, so a contributed
form gets session lifetime, event delivery and close handling for free. **No
protocol is added or changed.**

#### The rules

| Rule | Why |
|---|---|
| The **built-in names are matched first**: `autoConnect`, `messages`, `snippetForm`, `nodeProperty`. Your factory is only asked for a name none of them claims. | A host can **add** a form, never shadow or break a built-in one — the same rule `IMenuContribution` follows for menu rows. |
| Return `null` for a name you do not own. | The server then answers `unknown form kind: <name>` instead of opening an empty panel. |
| Throwing is contained. | The client is shown the reason and the session stays usable; a form must not take the language server down. |
| The name must not change once published. | It crosses the wire (the client sends it back to `rtl/ui/open`). |

#### What the form is told: `UiFormRequest`

All public types — nothing from the server's internals (`InMemoryFile`,
`JsonElement`) is handed over, so a host does not couple to this implementation.

| Property | Contents |
|---|---|
| `FormName` | The name the client asked for. |
| `NodeKind` | `file` / `instance` / `folder` / `project`, or null when opened without a node. |
| `NodeLabel` | The node's display label, or null. |
| `File` | `IVerilogSourceFile` for a file / instance node. **Null for a folder or project.** |
| `DirectoryPath` | **The directory the node acts on**: a folder node's own path, or a file's parent. |
| `ProjectRoot` | The workspace folder the target belongs to. |
| `RelativePath` / `FsPath` | Workspace-relative and absolute path of the node's file. |
| `InstancePath` | `u_mid.u_leaf`, or null. |
| `Arguments` | `IReadOnlyDictionary<string, string>` — free-form, passed through untouched. |

The server resolves the locations (it owns the project and path rules), so a form
does not have to re-derive them — a host that did would be a second implementation
of `ResolveMenuDirPath` and disagree the first time a multi-root workspace opened.

**A form does not need a document.** `File` is null for a folder / project target,
which is what makes a settings screen possible at all.

#### `Arguments`: one form name, several entry points

`Arguments` is the `arguments` object the client sends with `rtl/ui/open`. Use it
so one form can be reached from several places without a name per place:

```jsonc
// rtl/ui/open
{ "kind": "myForm", "nodeKind": "folder", "fsPath": "/work/rtl",
  "arguments": { "section": "simulation" } }
```

Only **string** values are carried. A non-string is skipped rather than
stringified, so a client bug cannot silently become the literal text `"True"` in
a form field.

#### Building the screen: `UiForm` + items

Write the form as a `UiForm` (or your own `IUiController`) — do not hand-build
`UiNode` trees:

```csharp
UiForm form = new() { Title = "My Settings" };
UiInputItem command = form.Add(new UiInputItem
{
    Id = "command",                 // echoed back as the event's nodeId
    Label = "Command line",
    Value = request.Arguments.TryGetValue("commandLine", out var s) ? s : "",
});
UiInputItem notes = form.Add(new UiInputItem { Label = "Notes", MultiLine = true });

UiButtonItem apply = form.Add(new UiButtonItem { Label = "Apply", Style = UiStyle.Primary });
apply.Clicked = _ => form.Close();

command.Changed = _ => apply.Enabled = !string.IsNullOrWhiteSpace(command.Value);
```

- `UiForm.Contents` **is** the UI: add items, change their properties, and
  `Build()` projects them onto the wire.
- **Events are handlers, not id strings.** `Clicked` / `KeyPressed` / `Changed`
  are ordinary C# closures, so nothing parses `"accept:3"` back into a decision.
- **Ids are assigned for you** when you leave `Id` empty, and stay with the item
  for its lifetime — an in-flight event still addresses the same item.

#### Text fields: `UiInputItem`

| Property | Meaning |
|---|---|
| `Label` / `Value` | Caption and current text. **The value is authoritative on the server**; the host only reports what was typed. |
| `MultiLine` | Render a text area instead of a single-line box. It is the *only* difference — one widget, not two. |
| `IsReadOnly` | Cannot be edited, but **can still be selected and copied**. Use it for a resolved path or a computed command line. |
| `Enabled` | `false` greys the field out: it does not apply right now. |
| `Placeholder` | Shown while the value is empty. |

`IsReadOnly` is **not** the same as `Enabled = false`: a read-only value must stay
copyable, which a disabled control is not. The item also **refuses the edit on the
server side**, so a client cannot replace a value the server resolved.

Typing arrives as `UiEvent { Kind = "input", NodeId = <field id>, Value = <new text> }`
— the existing event shape, no new event type. `UiForm` updates `Value` and then
calls `Changed`, so your handler already sees the new text. `input` is routed
separately from `click` on purpose: typing is not "the user activated this row",
so a form can re-validate on every keystroke.

#### Reaching the form from the menu

A form needs an entry point. The cheapest one reuses the **existing** "open a
form" mechanism (the Property row uses it too): return a `FormKind` from a
contributed menu row and nothing else.

```csharp
HierarchyMenuCatalog.Register(new HierarchyMenuCatalog.Entry
{
    Id = "myForm.open",
    Label = "My Settings…",
    Targets = HierarchyMenuCatalog.AppliesTo.All,   // folder / project included
    Hosts = HierarchyMenuCatalog.Hosts.VsCode,
    Action = HierarchyMenuCatalog.ActionKind.None,  // no built-in meaning
    ContributedByHost = true,                       // the wrapper runs it
    Group = 70,
});

// IMenuContribution.Invoke
return new NavigateNodeMenuBuilder.InvokeResult
{
    Title = "My Settings",
    FormKind = "myForm",        // <- the client sends this to rtl/ui/open
};
```

`FormKind` with empty `Text` means "open a form"; the client then sends
`rtl/ui/open` with that kind **and the node description**, which is how the form
learns its folder. The native right-click menu additionally needs
`npm run generate-menu` (see below).

### Running the server's hierarchy walk from a row — `HierarchyAnalysis`

A row that needs the design parsed to its leaves (a file list, a simulator run, a
lint pass) must **not** walk the hierarchy itself. The server exposes its own walk
through `LspServerOptions.HierarchyAnalysis`:

```csharp
// WrapperServerOptions.Build / Program.cs
LspServerOptions options = new()
{
    HierarchyAnalysis = request =>
    {
        // Returning a result is the signal "I want an analysis"; the server then
        // performs the walk and hands back ITS report (the counts a caller reads
        // are the server's, not whatever was returned here).
        return new HierarchyAnalysisResult();
    },
};
```

`HierarchyAnalysisResult` reports facts, and whether the result is good enough is
the host's decision:

| Property | Meaning |
|---|---|
| `ParsedInstanceCount` | How many instance nodes the walk materialised. |
| `VisitedFileCount` | How many files it actually visited. **0 means "nothing had to be re-walked"** — the second call on an unchanged design is nearly free. |
| `WasCancelled` | The walk was cancelled (an edit, or a newer request), **or** the workspace was still being prepared and the analysis gave up waiting (20 s). A partial list is possible. |
| `WasTruncated` | The walk hit the depth cap, so it may be incomplete. |
| `UnresolvedNames` | Names still unresolved after the pass, as `RelativePath:Name`. The pass re-parses the files that reported one, so what is left is either genuinely missing or a cross-project reference it could not see. |

**`WasCancelled` is not an error.** It means "this may be short" — report it to
the user instead of writing a file list that silently omits modules.

The request (`HierarchyAnalysisRequest`) carries the node the way the tree
addresses it (`Uri` + `InstancePath`), so the walk resolves exactly the node the
user clicked. The types live in `SystemVerilogCore.Data` because they are plain
data: the wrapper can name them without referencing the server's internals.

The worked example is `WrapperFormContribution` (`wrapperForm.settings`): a form
with a single-line field, a multi-line box and read-only facts, reachable from
every node kind including a folder. It is registered **unconditionally** — unlike
`examples`, because the row and the factory must be registered together or the
row would be a dead entry.

### `id` naming

`id` becomes the VS Code command `systemverilogLsp.hierarchy.<id>`, so it must not
change once published.

### Native menu vs `Show Menu…`

A settings row appears **immediately** in the RTL Hierarchy's `Show Menu…`
QuickPick. The **native right-click menu** additionally needs `package.json`
rewritten, because VS Code declares `contributes` statically:

```
cd RtlEditorVscodeExtension
npm run generate-menu     # or: npm run check-menu
```

That generator runs **this wrapper**, which is why the rows reach the file at
all - running the bare server would leave them out.

## Command line

Every command the server accepts is forwarded to the same implementation, so the
wrapper is a drop-in replacement:

| Command | Purpose |
|---|---|
| *(none)* | serve LSP over stdin/stdout |
| `--port <n>` | serve LSP over TCP on the loopback interface (debugging) |
| `--selftest` | drive a synthetic session and print the responses |
| `--write-hierarchy-menu-manifest <package.json>` | rewrite the menu blocks and badge icons |
| `--check-hierarchy-menu-manifest <package.json>` | verify them (exit 1 when stale) |
| `--hierarchy-menu-manifest` | print the manifest as JSON (diagnostics) |
| `--settings <path>` | **wrapper only**: settings file to use |
| `--wrapper-tool-commands` | **wrapper only**: print contributed tool id → command as JSON |
| `--write-sample-settings [path]` | **wrapper only**: write/print the sample settings |

## How the wrapper uses Core / Server (the rules)

The wrapper sits in front of two assemblies it does **not** own:

```
SystemVerilogCore          data + rules + parser (UI-free)
        ^
SystemVerilogLanguageServer   the reference host: it reads Core and speaks LSP
        ^
SystemVerilogLanguageServerWrapper   THIS binary: config + extra rows/forms
        ^
RtlEditorVscodeExtension      display only
```

Four rules decide what the wrapper may do. They are not style preferences - each
one exists because the alternative produced a bug.

### 1. The wrapper holds no data

No parse result, no item tree, no buffer, no file table. Everything it shows or
reports comes from `SystemVerilogCore` **through the server**, in the request the
server hands over (`UiFormRequest`, `NavigateNodeMenuContext`,
`HierarchyAnalysisRequest`).

**Why.** Two owners of the tree means two answers to "what does this file
declare", and the wrapper's copy would be the stale one - it has no updater.

### 2. Ask the server; do not reimplement its rules

The wrapper's job is to **add** behaviour, never to decide what the server
already decides. Concretely:

| The wrapper wants | It uses | It must NOT |
|---|---|---|
| the files a simulator would compile | `HierarchyAnalysis` (the server's own walk) | walk the hierarchy itself |
| which directory a node acts on | `NavigateNodeMenuContext.DirPath` | call `Path.GetDirectoryName` on the node path |
| which project a file belongs to | `UiFormRequest.ProjectRoot` | match paths against its own list |
| whether a row applies to a node | `GetDisabledReason(context)` | guess from the node kind alone |
| the text of a form | `UiForm` + `UiInputItem` | build `UiNode` trees by hand |

**Why `HierarchyAnalysis` and not a walk of its own.** The walk's safety rules -
path-local cycle detection, the depth cap, the re-parse flags, yielding to a
foreground request - live in the server and are the reason it terminates. A
second implementation would drift, and the failure mode is a compile list that is
silently short. The wrapper **cannot** write one anyway: every type it would need
(`InMemoryFile`, the walk itself) is `internal`.

**Why the directory comes from the context.** `ResolveMenuDirPath` has a rule
(folder nodes act on themselves, files on their parent) that already caused one
reported bug. A host that re-derived it would disagree the first time a
multi-root workspace opened.

### 3. Fallback, never override

Every hook the wrapper installs returns `null` for anything it does not own, and
the server keeps its own behaviour:

| Hook | The wrapper is asked | Built-in names |
|---|---|---|
| `IMenuContribution.Invoke` / `GetDisabledReason` | only for rows with `ContributedByHost = true` | the server answers first |
| `IMenuContribution.BuildSnippet` | only after the server's own snippets | can never be redefined |
| `LspServerOptions.FormFactory` | only for a name the built-in switch does not claim (`autoConnect`, `messages`, `snippetForm`, `nodeProperty`) | cannot be shadowed |
| `LspServerOptions.ConfigureProjectSettings` | once per project, **after** the defaults are in place | `Action`, so tables can only be added to |

`ConfigureProjectSettings` is an `Action<settings, context>` and not a
`Func<settings>` on purpose: a factory would let a wrapper replace the object,
and a wrapper that forgot one table would produce a server where `$display` is
"an unsupported system task" with nothing saying why. Overwriting an **existing**
entry is allowed (a simulator with its own `$display`); keep the standard
behaviour by adding keys only.

### 4. An empty settings file changes nothing

The wrapper's central promise. A missing, unreadable or empty
`wrapper.settings.yaml` must leave the server byte-identical - which is why
`WrapperProjectSettingsContribution.Build` returns **`null`** rather than an empty
action when nothing is configured, and why `examples` is off by default.

`WrapperSettingsTests` pins it (`an empty settings file behaves exactly like the
server`), and `--selftest` with and without the file is the manual check.

### The four hooks, in one place

| Hook | Question it answers | Lifetime |
|---|---|---|
| `IMenuContribution` | what does this row do for this node? | once per session |
| `FormFactory` | build a form the server does not define | per `rtl/ui/open` |
| `HierarchyAnalysis` | run the server's walk and report what it did | per request |
| `ConfigureProjectSettings` | add to a project's parser settings | once per project, before the first parse |

Each is a delegate on `LspServerOptions`, installed by
`LspServerHost.RunLoopAsync` before the first request arrives. A host that
installs none of them gets the bare server.

## Boundaries

The wrapper holds **no** parse result, tree or buffer: the project data belongs
to `SystemVerilogCore`, and the wrapper only reads what the server hands it. It
registers rows and answers questions about those rows. That is what keeps
"the wrapper adds features" from becoming "a second data owner".

The same holds for forms. A contributed form owns its **own screen state** (what
the user typed, which section is open) and nothing else: the file, the parse
result and the node description arrive in `UiFormRequest`, already resolved by
the server. The wrapper never keeps a copy of them. The **interaction model
belongs to the form**; the **session, event delivery and close handling belong to
the server**.

## Tests

`SystemVerilogLanguageServer.Tests/WrapperSettingsTests.cs` covers the settings →
catalog → wire path, including the guarantees that matter most:

- a wrapper with an empty settings file behaves **exactly** like the server,
- a settings row can never replace a built-in row,
- registration is idempotent (a reload cannot duplicate rows),
- a row the wrapper does not own falls through to the server's own handling.

`ProjectSettingsExtensionTests` covers the project-settings hook:

- the hook runs on a **fully populated** catalogue (a host cannot ship a server
  where `$display` is unknown by forgetting a table),
- it runs **once per project**, and before anything has parsed with it,
- a contributed system task name is accepted by the parser, and an **overridden**
  one replaces the standard entry,
- with no hook every default is kept,
- the annotation delimiter is honoured by the port-group / sync readers (they
  used to compare against a literal `":"`).

`HierarchyAnalysisApiTests` covers the analysis hook: the host's request and the
built-in Simulation Setup row run the same walk, the request / result are public
data only, and with no hook installed nothing changes.

`WorkspacePreparationTests` covers the startup contract: `initialize` answers
before the workspace is ready, a hierarchy request during preparation is answered
(not refused), `Ready` pushes `rtl/workspaceState` and a hierarchy invalidation,
and an edit releases anything waiting.

`ContributedFormTests` and `WrapperFormContributionTests` cover the form hook:

- an unknown form name reaches the host factory; a **built-in name does not**,
- a factory that returns `null` yields the server's `unknown form kind`,
- a factory that **throws** is reported and the server keeps answering,
- the returned controller receives `rtl/ui/event`, and `rtl/ui/close` drops it,
- a form opens on a **folder with no document**, and gets the directory, the
  project root and its arguments,
- typing into a field updates the server-side value and re-renders.

```
dotnet test SystemVerilogLanguageServer.Tests/SystemVerilogLanguageServer.Tests.csproj
```

The same properties can be checked by hand with the binary:

| Guarantee | How to check |
|---|---|
| an empty settings file behaves **exactly** like the server | run `--selftest` with and without the file; the responses must match |
| a settings row can never replace a built-in row | put a built-in id (e.g. `openInExplorer`) in the file; the built-in row keeps its behaviour |
| registration is idempotent (a reload cannot duplicate rows) | `--hierarchy-menu-manifest` after a reload; each id appears once |
| a row the wrapper does not own falls through to the server | invoke a built-in id through `rtl/hierarchyMenuInvoke` |
| a form opens on a folder (no document) | right-click a **folder** node → `Wrapper Settings…`; the form opens and names that folder |
| typing reaches the server | type in `Command line`; `Apply` goes from greyed out to enabled |

```
SystemVerilogLanguageServerWrapper --settings my.settings.yaml --hierarchy-menu-manifest
SystemVerilogLanguageServerWrapper --settings my.settings.yaml --wrapper-tool-commands
SystemVerilogLanguageServerWrapper --settings my.settings.yaml --selftest
```

A malformed settings file is not a test failure either: it leaves the server's
defaults in place and prints one line to stderr.
