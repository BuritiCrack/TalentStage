# Delete a workgroup: notification and refreshed list

After deletion is confirmed and the API returns a successful response, the list is fetched again and the notification **«Grupo de trabajo eliminado.»** appears with a success icon. This Spanish notification is a literal UI message (meaning “Workgroup deleted”).

## Expected behavior

- **Confirm:** sends a single DELETE to `/api/workgroups/{id}`. The existing loading mechanism then reloads the list and total page count, preserving the event, filter, and current page. The deleted card disappears; if no results remain, the existing empty state appears.
- **Cancel:** sends no DELETE, does not reload the list, and displays no success notification.
- **Error:** preserves the existing error message without reloading, repeating the DELETE, or announcing success.
- **404:** preserves the existing navigation to `/workGroups`, without reloading or displaying a successful-deletion notification.

The change is limited to visual feedback and refreshing the list. It does not modify the API, permissions, deletion rules, or production concurrency.

## Automated verification

`WorkGroupDeletionUiTests` dispatches the `onclick` event registered by the rendered component and simulates JavaScript through `IJSRuntime`, completing SweetAlert's public callback. It checks queries, rendered cards, and the exact message sent to SweetAlert in `Html`, including its icon.

- RED before the change: 3 behavioral failures and 3 passing cases.
- Focused tests: 6 passed, 0 failed, 0 skipped.
- Full suite: 136 passed, 0 failed, 0 skipped.
- Release build with analyzers: successful, with no errors; the known CS0649 and CS0414 warnings remain.

The test class runs without parallelism because SweetAlert shares a static dictionary of pending requests; the click has a maximum wait of 10 seconds. This does not alter the global test configuration.

These checks do not replace visual browser validation or imply review approval. Earlier attempts with harness errors and the timeout remain recorded in the execution history.
