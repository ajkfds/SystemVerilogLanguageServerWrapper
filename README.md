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

examples:
  # Registers the worked example from WrapperExampleContribution (see below).
  enabled: true
```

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

## Boundaries

The wrapper holds **no** parse result, tree or buffer: the project data belongs
to `SystemVerilogCore`, and the wrapper only reads what the server hands it. It
registers rows and answers questions about those rows. That is what keeps
"the wrapper adds features" from becoming "a second data owner".

## Tests

`SystemVerilogLanguageServer.Tests/WrapperSettingsTests.cs` covers the settings →
catalog → wire path, including the guarantees that matter most:

- a wrapper with an empty settings file behaves **exactly** like the server,
- a settings row can never replace a built-in row,
- registration is idempotent (a reload cannot duplicate rows),
- a row the wrapper does not own falls through to the server's own handling.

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

```
SystemVerilogLanguageServerWrapper --settings my.settings.yaml --hierarchy-menu-manifest
SystemVerilogLanguageServerWrapper --settings my.settings.yaml --wrapper-tool-commands
SystemVerilogLanguageServerWrapper --settings my.settings.yaml --selftest
```

A malformed settings file is not a test failure either: it leaves the server's
defaults in place and prints one line to stderr.
