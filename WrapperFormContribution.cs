using System;
using System.Collections.Generic;
using SystemVerilogCore.Ui;
using SystemVerilogLanguageServer.Server;

namespace SystemVerilogLanguageServerWrapper;

/// <summary>
/// A form the <b>wrapper</b> defines, opened through
/// <see cref="LspServerOptions.FormFactory"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>What this proves.</b> The server's form vocabulary was display-only, so a
/// host could render a form but the user could not fill anything in - and
/// <c>rtl/ui/open</c> was a fixed switch, so a host had no way to add a form at
/// all. This contribution exercises the whole path end to end: a name the server
/// does not know, a controller the host owns, fields the user types into, and a
/// form that opens on a FOLDER with no document behind it.
/// </para>
/// <para>
/// <b>It is a real (if small) settings form, not a mock.</b> It shows the target
/// the menu row was invoked on - directory, project root, file - and lets the
/// user edit two values, because those are the two things a contributed form
/// most needs to demonstrate: <i>where am I</i> and <i>what did I type</i>.
/// </para>
/// <para>
/// <b>Why the wrapper and not the server.</b> Nothing here is a rule about
/// SystemVerilog. It is a host's own screen, which is exactly what the factory
/// exists for: the server stays the authority on the language and the plumbing,
/// the host adds its own UI without a second server.
/// </para>
/// </remarks>
public static class WrapperFormContribution
{
    /// <summary>
    /// The form name the wrapper answers. A client asks for it with
    /// <c>rtl/ui/open</c> and <c>kind: "wrapperSettings"</c>.
    /// </summary>
    /// <remarks>
    /// Prefixed so it cannot collide with a built-in form name, and stable
    /// because it crosses the wire.
    /// </remarks>
    public const string SettingsFormName = "wrapperSettings";

    /// <summary>
    /// The hierarchy menu row that opens the form. Prefixed like the wrapper's
    /// other rows so it cannot collide with a server row.
    /// </summary>
    public const string SettingsMenuId = "wrapperForm.settings";

    /// <summary>
    /// Registers the row that opens the form.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Every node kind, including folder and project.</b> That is the point of
    /// the feature: a settings form is not about a row of code, so it has to be
    /// reachable where there is no file - the folder the user right-clicked.
    /// </para>
    /// <para>
    /// The row answers with a <see cref="SystemVerilogCore.Menus.NavigateNodeMenuBuilder.InvokeResult.FormKind"/>,
    /// which is the server's existing "open a form" mechanism (the Property row
    /// uses it too). The client sends that kind back to <c>rtl/ui/open</c>, the
    /// factory claims it, and the session / event / close plumbing is the
    /// server's. No new protocol.
    /// </para>
    /// <para>
    /// Idempotent, like every other catalog registration: re-registering the same
    /// id replaces the row in place, so a reload cannot duplicate it.
    /// </para>
    /// </remarks>
    public static void RegisterRows()
    {
        SystemVerilogCore.Menus.HierarchyMenuCatalog.Register(
            new SystemVerilogCore.Menus.HierarchyMenuCatalog.Entry
            {
                Id = SettingsMenuId,
                Label = "Wrapper Settings\u2026",
                Detail = "open the form this wrapper defines",
                // Folder and project included on purpose: a form with no document
                // is the case this feature was added for.
                Targets = SystemVerilogCore.Menus.HierarchyMenuCatalog.AppliesTo.All,
                Hosts = SystemVerilogCore.Menus.HierarchyMenuCatalog.Hosts.VsCode,
                // No built-in meaning: the wrapper runs it.
                Action = SystemVerilogCore.Menus.HierarchyMenuCatalog.ActionKind.None,
                Group = 70,
                VsCodeIcon = "$(gear)",
                ContributedByHost = true,
            });
    }

    /// <summary>Removes the row again (used by the tests).</summary>
    public static void UnregisterRows()
        => SystemVerilogCore.Menus.HierarchyMenuCatalog.Unregister(SettingsMenuId);

    /// <summary>
    /// Runs the row, or null when <paramref name="id"/> is not the wrapper's.
    /// </summary>
    /// <remarks>
    /// Answering with <c>FormKind</c> and no text is the contract for "open a
    /// form": the client opens <c>rtl/ui/open</c> with that kind and the node
    /// description, which is how the form learns its folder.
    /// </remarks>
    public static SystemVerilogCore.Menus.NavigateNodeMenuBuilder.InvokeResult? Invoke(
        string id,
        SystemVerilogCore.Menus.NavigateNodeMenuContext context,
        string? argument)
    {
        if (!string.Equals(id, SettingsMenuId, StringComparison.Ordinal)) return null;

        return new SystemVerilogCore.Menus.NavigateNodeMenuBuilder.InvokeResult
        {
            Title = "Wrapper Settings",
            FormKind = SettingsFormName,
        };
    }

    /// <summary>
    /// Builds the form for <paramref name="request"/>, or null when the name is
    /// not the wrapper's (the server then reports the unknown kind).
    /// </summary>
    public static IUiController? CreateForm(UiFormRequest request)
    {
        if (request == null) return null;
        if (!string.Equals(request.FormName, SettingsFormName, StringComparison.Ordinal))
        {
            return null;
        }

        return new SettingsForm(request);
    }

    /// <summary>
    /// The settings form itself: a few read-only facts about the target plus two
    /// editable fields.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>It is an <see cref="UiForm"/>, not a controller written by hand.</b>
    /// That is the point of the mutable layer: the structure IS the state, so
    /// there is no <c>Handle</c> switch to keep in step with the layout and no id
    /// string to parse back into a decision.
    /// </para>
    /// <para>
    /// <b>The typed values live here.</b> <see cref="UiInputItem.Value"/> is the
    /// authority; the form re-renders from it on every keystroke, so the server
    /// round trip is what keeps the client and the form agreeing.
    /// </para>
    /// </remarks>
    private sealed class SettingsForm : IUiController
    {
        private readonly UiForm _form = new();
        private readonly UiInputItem _commandLine;
        private readonly UiInputItem _notes;

        public SettingsForm(UiFormRequest request)
        {
            _form.Title = "Wrapper Settings";
            _form.Subtitle = "a form the wrapper defines; the server only routes the events";

            // ---- what the menu row was invoked on ---------------------------
            // Read-only on purpose: these are facts the SERVER resolved (it owns
            // the project / path rules), and the user must be able to copy them
            // even though they cannot change them - which is what `readOnly`
            // means as opposed to `enabled: false`.
            _form.Add(new UiLabel
            {
                Text = "target",
                Kind = UiTextKind.Muted,
            });
            _form.Add(Fact("node", request.NodeKind ?? "(no node)"));
            _form.Add(Fact("directory", request.DirectoryPath ?? "(none)"));
            _form.Add(Fact("project root", request.ProjectRoot ?? "(none)"));
            _form.Add(Fact("file", request.FsPath ?? "(none)"));
            _form.Add(Fact("relative path", request.RelativePath ?? "(none)"));

            // Arguments the client sent, so one form name can serve several entry
            // points. Shown as facts because a real form would read the one it
            // cares about and act on it.
            foreach (KeyValuePair<string, string> argument in request.Arguments)
            {
                _form.Add(Fact("argument: " + argument.Key, argument.Value));
            }

            _form.Add(new UiSeparator());

            // ---- the editable part ------------------------------------------
            // The single-line case, seeded from what the server resolved so the
            // user edits something real rather than an empty box.
            _commandLine = _form.Add(new UiInputItem
            {
                Id = "commandLine",
                Label = "Command line",
                Value = request.Arguments.TryGetValue("commandLine", out string? seed) ? seed : "",
                Placeholder = "e.g. xrun -f filelist.f",
            });

            // The multi-line case: a notes / script box. Same widget, different
            // height - which is the whole reason `multiLine` is a flag rather
            // than a second node type.
            _notes = _form.Add(new UiInputItem
            {
                Id = "notes",
                Label = "Notes",
                MultiLine = true,
                Placeholder = "anything worth remembering",
            });

            // A change handler: the value is already updated when this runs, so it
            // can react (validate, enable a button, ...). Kept simple here, but it
            // is the hook a real form would use to re-validate on every keystroke.
            _commandLine.Changed = _ => UpdateApplyState();

            _form.Add(new UiSeparator());

            UiButtonItem apply = _form.Add(new UiButtonItem
            {
                Id = "apply",
                Label = "Apply",
                Style = UiStyle.Primary,
            });
            apply.Clicked = _ => _form.Close();

            UiButtonItem cancel = _form.Add(new UiButtonItem
            {
                Id = "cancel",
                Label = "Cancel",
                Style = UiStyle.Secondary,
            });
            cancel.Clicked = _ => _form.Close();

            UpdateApplyState();
        }

        /// <summary>
        /// Enables Apply only when there is something to apply.
        /// </summary>
        /// <remarks>
        /// The kind of rule that belongs in the form and not in the client: the
        /// host knows what makes this screen valid, so the button's enabled state
        /// is computed here and merely DRAWN by the client.
        /// </remarks>
        private void UpdateApplyState()
        {
            if (_form.Find("apply") is UiButtonItem apply)
            {
                apply.Enabled = !string.IsNullOrWhiteSpace(_commandLine.Value);
            }
        }

        /// <summary>A read-only fact row: a caption and its value.</summary>
        private static UiPanel Fact(string caption, string value)
        {
            UiPanel row = new() { Horizontal = true, Gap = 8 };
            row.Items.Add(new UiLabel { Text = caption + ":", Kind = UiTextKind.Muted, NoWrap = true });
            // An input rather than a label, so the value can be SELECTED and
            // copied: that is what readOnly is for, and a label cannot do it.
            row.Items.Add(new UiInputItem
            {
                Value = value,
                IsReadOnly = true,
            });
            return row;
        }

        /// <inheritdoc />
        public UiNode Build() => _form.Build();

        /// <inheritdoc />
        public UiActionResult Handle(UiEvent uiEvent) => _form.Handle(uiEvent);
    }
}
