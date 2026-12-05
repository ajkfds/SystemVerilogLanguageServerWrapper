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
| `--write-hover-grammar <extension folder>` | rewrite the hover TextMate grammar |
| `--check-hover-grammar <extension folder>` | verify it |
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
