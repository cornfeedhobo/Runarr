# Jobs and History browser contract

Use the existing authenticated shell, URL base, theme and localization. Keep Jobs at `/`. Add History immediately below Jobs in the sidebar at `/jobs/history`. Preserve `/settings/applications` and `/system/tasks`. Keep `/history` retired. Use the [API contract](jobs-api.md) for data and the supplied pages for presentation.

## Shared table

Match the [Indexers](../../../example-indexers-table.html) and [History](../../../example-history-table.html) examples with one full-width table per page. Use the existing Table, TableRow and TableRowCell components. Keep the shared header aligned with the rows, a narrow leading indicator, thin separators, single-line cells and right-aligned actions. Highlight the row on hover and focus within. At 1280 × 800 and 100% zoom, target 38 px rows (34–42 px), with at least ten ordinary jobs visible under the header. Reports and extra apps add zero row height.

| Page | Default columns, in order | Always visible |
| --- | --- | --- |
| Jobs | Status · Job Name · Type · Applications · Schedule · Next Run · Actions | Status, Job Name, Actions |
| History | App status · Job Name · Application · Trigger · Date · Elapsed Time · Details | App status, Job Name, Application, Date, Details |

Use a gear in the trailing header. Set mandatory columns to `isModifiable: false`. Render cells in the configured visible order. Persist independent `jobs.columns` and `jobHistory.columns` using the store's column merge by name. Keep the legacy `history` migrator unchanged. Omit a page-size control.

Use a focusable sort button, visible direction icon and `aria-sort` on the sorted header. Provide localized names for every icon including gear, paging and disabled actions. Give status a text equivalent and explain disabled controls with accessible text. Reveal truncated labels on keyboard and touch. At 375 px use horizontal table scrolling and keep dialogs and actions within the viewport. Restore focus to the opener when a dialog closes, or the nearest remaining row or page heading when the opener disappears.

## Jobs

- Show Add Job in the toolbar even on an empty installation. Request the lightweight definitions list. Default to name ascending with ID as a stable tie-break. Job Name reverses the direction. Show a status legend and counts for all, scheduled and manual-only jobs below the table.
- Waiting or Running wins. Otherwise, all selected apps available means Ready. Some or zero available means Some apps missing or All apps missing. A network failure on the last run does not change current configuration availability.
- Name and wrench open the same editor. Display the localized registered type once. Show selected app labels in order, an overflow count and a focusable disclosure of the full list including missing IDs. Show Manual only or Every N min and a local Next Run or a dash.
- Order actions Run Now, History, Edit. Scope pending Run Now to this row. Update it on acceptance and refresh after a conflict. Disable Run Now on an all-missing job. While busy also disable the name link, wrench and deletion. History stays available. Starting one job never closes another editor.
- History navigates to `/jobs/history?jobId=7` for definition 7. A visible result's Details is one more action.

## Add Job and Edit Job

Keep one `EditJobModal` with a locally scoped width and compact spacing. At 1280 × 800, the complete closed-picker, error-free dialog fits within 820 × 420 px. Keep its dimensions identical with two or 20 compatible apps. All fields and footer actions are visible. On narrow screens or expansion, allow the body to scroll independently of the footer.

1. **Job type** uses the registered catalog dropdown. Default to Queue - remove downloads with hash filenames and prefill the new name. Show the selected type’s name, description and supported apps to the right of the form. On small screens place the preview below the dropdown.
2. **Name** is editable and required. Preserve custom input across changes.
3. **Applications** opens a bounded, scrollable list with named provider instances, checkboxes, Select all and Clear. Keep selection order. Select all captures the compatible IDs available now. Later additions stay unselected. Show a single name or a count when collapsed. Flag missing or incompatible selections and allow removal. With no compatible apps link to Settings → Apps.
4. **Interval** is blank for manual or a positive whole number of minutes. Retain raw text during editing.

Save applies the [definition validation](../data-model.md#stored-records) and shows errors at the affected fields. Disable invalid saves. Cancel discards the draft. Offer Delete for an idle edit only. Confirm that future runs stop and retained history remains until its original expiry. Cancelling confirmation returns to the edit unchanged. If the job becomes busy, explain the lock and preserve edits with Save and Delete unavailable. If removed, prevent saving to another job. No report, trigger control or scan on save.

## History

- Sidebar entry opens all runs. Show an active job filter with its ID and available label. Clear returns to all jobs on page 1. A deleted or never-run definition keeps a valid filtered view. Never match by name.
- Group adjacent rows by `runId`. Keep the recorded job name, shared local acceptance time and overall status visible. Use the run start for legacy dates, otherwise Unknown. Show a group boundary and a run identifier to distinguish equal names and times. Mark a page continuation and repeat the group context. No summary row.
- Each app has its own status, captured name, trigger, elapsed time and information button. Mark missing live references separately from unknown original names. Show known IDs alongside Unknown. Use a dash when app timing is incomplete. Default Date descending. Reversing Date starts on page 1 and preserves selection order within groups.
- Use TablePager with first, previous, current/total pages, next, last and the matching app count. Disable unavailable directions. Honor the returned page after clamping. Empty results show zero and an explicit empty message. Distinguish loading, failed reads with Retry, and successful empty reads.
- Open one read-only History Details dialog above the row loop. Show the recorded job, type, trigger, time, overall state, selected app, its state and timing, counts, findings, titles, references, candidate leaf names and safe failure or unchecked reasons as available. Reuse the report formatting from `JobResult.tsx`. Display server states directly. Only a complete checked result can claim a clean scan. Closing preserves page, direction and filter.

## Refresh and expiry

Keep sort, filter, page and selected result ID in the route query. Use router location state on the current entry for only the four draft fields and original definition ID or Add mode. Restore and revalidate after reload. Clear on cancel, successful save or deletion. Never persist reports, credentials or connection settings.

Register one page populator for the mounted page. Refresh on `jobs`, `applications` and reconnect. Guard list and detail requests separately against stale responses. A new row may push an open result off-page. Refetch Details by its original ID until dismissed or expired. Preserve a valid draft through a retry or 409.

Use `serverTime` to schedule refresh at the earlier of the list's `nextExpiry` and the selected result's deadline. Recheck on tab resume and use bounded timer delays for long windows. At expiry clear affected rows and open evidence immediately, invalidate outstanding reads and refetch the clamped page. A 404 closes stale Details with an unavailable message. A network error offers Retry without extending known deadlines or presenting an empty success.
