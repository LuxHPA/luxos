// The functions of the page the panel uses besides those of the components.

export { uploadFile } from './upload.js';

/** The time zone of the browser, by its IANA name. */
export function timeZone() {
  return Intl.DateTimeFormat().resolvedOptions().timeZone;
}
