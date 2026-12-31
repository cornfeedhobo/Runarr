# Media Management UI contract

## Navigation and list

Both the Settings overview and sidebar open `/settings/mediamanagement` under the current URL base. Use the existing settings access rules and toolbar with Save hidden. Display **Media Management** and a single **Root Folders** section.

Fetch the [list](rootfolder.md) on entry and refresh. Show loading until data or an error arrives. Distinguish a successful empty list with **Add Root Folder** from a load error with **Retry**. On failed refresh, identify any retained rows as stale. Ignore late responses after a newer change or page exit.

| Column | Behavior |
| --- | --- |
| Path | Show the full path as text. Wrap long paths. Mark an inaccessible root **Unavailable** in text. |
| Free Space | Use the existing byte formatter, including for zero. Show a dash for unavailable or unknown values. |
| Actions | Provide a remove button with an accessible name including the path. Keep it available for missing paths. |

## Add and remove

- **Add Root Folder** opens the existing folder-only browser. Operators can type or browse a path. Cancel sends no change. OK submits the selection once. Insert the returned row in path order only after success.
- **Remove** opens a confirmation naming the exact path and stating that files and directories will stay on disk. Cancel or dismissal leaves the list untouched. Confirm deletes by saved ID. Remove the row only on success.
- Guard repeated clicks and Enter while a change is pending. Show a validation reason or a localized action error. Allow correction and retry. Refresh on a stale ID or ambiguous outcome before resubmitting.
- Preserve keyboard navigation and return focus to the triggering control or a surviving action after removal. Localize headings, summary, labels, warnings, errors and confirmation in Runarr’s English catalog. Check narrow layouts and paths containing spaces or punctuation.

No movie import links, unmapped counts, app selectors or automatic remote changes appear on this page.
