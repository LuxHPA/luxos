// The upload of a large file to the panel over plain HTTP, outside the connection of the pages: the file goes in
// pieces, each at the offset where the panel says the file ends, so after a dropped connection the upload asks how much
// arrived and goes on from there. The panel reports the progress to the page itself.

/** The size of a piece. */
const PIECE = 8 * 1024 * 1024;

/** How long the upload goes on trying without a piece arriving before it gives up. */
const PATIENCE = 5 * 60 * 1000;

/** The longest pause between two tries. */
const LONGEST_PAUSE = 10 * 1000;

/** A failure that another try does not mend. */
class Refused extends Error {}

/** Waits a while. */
function pause(milliseconds) {
  return new Promise((resolve) => setTimeout(resolve, milliseconds));
}

/** The bytes the panel holds, or null once it ended the upload. */
async function received(address, ticket) {
  const response = await fetch(address, { headers: { 'X-Upload-Ticket': ticket }, cache: 'no-store' });
  if (response.status === 404) {
    return null;
  }
  if (!response.ok) {
    throw new Error(`HTTP ${response.status}`);
  }
  return (await response.json()).received;
}

/** Sends a piece from an offset; answers the bytes the panel holds after it, or null once it ended the upload. */
async function send(address, ticket, file, offset) {
  const response = await fetch(address, {
    method: 'POST',
    headers: { 'X-Upload-Ticket': ticket, 'X-Upload-Offset': String(offset), 'Content-Type': 'application/octet-stream' },
    body: file.slice(offset, Math.min(offset + PIECE, file.size)),
  });
  if (response.status === 404) {
    return null;
  }
  // A piece that does not start where the file ends tells where it ends
  if (response.ok || response.status === 409) {
    return (await response.json()).received;
  }
  throw response.status >= 500 ? new Error(`HTTP ${response.status}`) : new Refused(`HTTP ${response.status}`);
}

/** Sends every piece of a file, trying again after a failure; tells the owner when it gives up. */
async function upload(address, ticket, file, owner) {
  let offset = 0;
  let progress = Date.now();
  let wait = 1000;
  while (offset !== null && offset < file.size) {
    try {
      offset = await send(address, ticket, file, offset);
      progress = Date.now();
      wait = 1000;
    } catch (error) {
      if (error instanceof Refused || error.name === 'NotReadableError' || Date.now() - progress > PATIENCE) {
        await owner.invokeMethodAsync('UploadStopped', ticket);
        return;
      }
      await pause(wait);
      wait = Math.min(2 * wait, LONGEST_PAUSE);
      try {
        offset = await received(address, ticket);
      } catch {
        // The panel is still out of reach: the next piece goes from the same offset, and the panel corrects it
      }
    }
  }
}

/** Starts the upload of the file chosen in a file input; the panel reports its progress and its end. */
export function uploadFile(input, address, ticket, owner) {
  const file = input?.files?.[0];
  if (file) {
    upload(address, ticket, file, owner);
  }
}
