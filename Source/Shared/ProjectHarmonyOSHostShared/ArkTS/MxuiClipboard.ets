import deviceInfo from '@ohos.deviceInfo';
import { BusinessError, pasteboard } from '@kit.BasicServicesKit';
import { util } from '@kit.ArkTS';
import { mxuiPaste } from './MxuiPaste';

// Entries travel as "format:base64" lines, see IOhosClipboardBackend.SendDataRequest.
const URI_LIST = 'text/uri-list';
// API 14 keeps several formats in one record. Before that each format is a record of its own.
const HAS_ENTRIES = deviceInfo.sdkApiVersion >= 14;

function isText(name: string): boolean {
  return name === pasteboard.MIMETYPE_TEXT_PLAIN || name === pasteboard.MIMETYPE_TEXT_HTML;
}

function decodeText(bytes: Uint8Array): string {
  return bytes.length === 0 ? '' : util.TextDecoder.create('utf-8', { ignoreBOM: true }).decodeToString(bytes);
}

export async function writeClipboard(payload: string): Promise<string> {
  const helper = new util.Base64Helper();
  const values: Record<string, pasteboard.ValueType> = {};
  const names: string[] = [];
  let uris: string[] = [];
  for (const line of payload.split('\n')) {
    const split = line.indexOf(':');
    const name = line.substring(0, split);
    const content = line.substring(split + 1);
    const bytes = content.length === 0 ? new Uint8Array(0) : helper.decodeSync(content);
    if (name === URI_LIST) {
      uris = decodeText(bytes).split('\n').map((uri: string) => uri.trim())
        .filter((uri: string) => uri.length > 0 && !uri.startsWith('#'));
      continue;
    }
    values[name] = isText(name) ? decodeText(bytes)
      : bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.byteLength) as ArrayBuffer;
    names.push(name);
  }
  let data: pasteboard.PasteData | undefined = undefined;
  if (names.length > 0) {
    if (HAS_ENTRIES) {
      data = pasteboard.createData(values);
    } else {
      data = pasteboard.createData(names[0], values[names[0]]);
      for (const name of names.slice(1)) data.addRecord(name, values[name]);
    }
  }
  for (const uri of uris) {
    if (data) data.addRecord(pasteboard.MIMETYPE_TEXT_URI, uri);
    else data = pasteboard.createData(pasteboard.MIMETYPE_TEXT_URI, uri);
  }
  if (!data) throw new Error('Nothing to copy');
  await pasteboard.getSystemPasteboard().setData(data);
  return '';
}

function holdsAny(types: string[]): boolean {
  const board = pasteboard.getSystemPasteboard();
  return types.some((type: string) => board.hasDataType(type));
}

/**
 * Reads the clipboard. Without the restricted permission the system refuses, or answers with nothing, until the user
 * taps its paste button. An anchor "window,x,y" allows to offer that button.
 */
export async function openClipboard(types: string[], anchor: string): Promise<pasteboard.PasteData> {
  const board = pasteboard.getSystemPasteboard();
  try {
    const data = await board.getData();
    if (data.getRecordCount() > 0 || !holdsAny(types)) return data;
  } catch (e) {
    if ((e as BusinessError).code !== 201 || !holdsAny(types)) throw new Error((e as BusinessError).message);
  }
  if (anchor.length === 0 || !await mxuiPaste.request(anchor)) throw new Error('The user has not allowed to read the clipboard');
  return await board.getData();
}

async function readValue(record: pasteboard.PasteDataRecord, name: string): Promise<pasteboard.ValueType | undefined> {
  if (HAS_ENTRIES) return record.getValidTypes([name]).length > 0 ? await record.getData(name) : undefined;
  if (record.mimeType !== name) return undefined;
  if (name === pasteboard.MIMETYPE_TEXT_PLAIN) return record.plainText;
  if (name === pasteboard.MIMETYPE_TEXT_HTML) return record.htmlText;
  if (name === pasteboard.MIMETYPE_TEXT_URI) return record.uri;
  return (record.data as Record<string, ArrayBuffer> | undefined)?.[name];
}

export async function readClipboard(payload: string, anchor: string): Promise<string> {
  const types: string[] = [];
  for (const name of payload.split('\n')) {
    if (name === pasteboard.MIMETYPE_TEXT_PLAIN) {
      // Other records can be read as text too.
      types.push(name, pasteboard.MIMETYPE_TEXT_HTML, pasteboard.MIMETYPE_TEXT_URI);
    } else {
      types.push(name === URI_LIST ? pasteboard.MIMETYPE_TEXT_URI : name);
    }
  }
  const data = await openClipboard(types, anchor);
  const helper = new util.Base64Helper();
  const encoder = new util.TextEncoder();
  const lines: string[] = [];
  const count = data.getRecordCount();
  for (const name of payload.split('\n')) {
    const uris: string[] = [];
    let found: pasteboard.ValueType | undefined = undefined;
    for (let i = 0; i < count && found === undefined; i++) {
      const value = await readValue(data.getRecord(i), name === URI_LIST ? pasteboard.MIMETYPE_TEXT_URI : name);
      if (name !== URI_LIST) found = value;
      else if (typeof value === 'string' && value.length > 0) uris.push(value);
    }
    if (uris.length > 0) found = uris.join('\r\n');
    // Text that is stored as something else, such as a link.
    if (found === undefined && name === pasteboard.MIMETYPE_TEXT_PLAIN) found = data.getPrimaryText() || undefined;
    let bytes: Uint8Array | undefined = undefined;
    if (typeof found === 'string') bytes = encoder.encodeInto(found);
    else if (found instanceof ArrayBuffer) bytes = new Uint8Array(found);
    if (bytes) lines.push(name + ':' + (bytes.length === 0 ? '' : helper.encodeToStringSync(bytes)));
  }
  return lines.join('\n');
}
