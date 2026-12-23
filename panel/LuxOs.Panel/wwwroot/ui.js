// The functions of the page that have no .NET API.

let unloadGuarded = false;
window.addEventListener('beforeunload', (event) => {
  if (unloadGuarded) {
    event.preventDefault();
  }
});

/** Makes leaving the page ask for a confirmation, or stop asking. */
export function guardUnload(guard) {
  unloadGuarded = guard;
}

export { themeMode, chooseTheme } from './theme.js';
export { showDialog, closeDialog } from './controls.js';
export { uploadFile } from './upload.js';

/** The time zone of the browser, by its IANA name. */
export function timeZone() {
  return Intl.DateTimeFormat().resolvedOptions().timeZone;
}
