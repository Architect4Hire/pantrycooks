#!/usr/bin/env node
// Seeds the recipe library of a local `aspire run` with the three recipes in `recipes.mjs` (RP.1.10, PC-163).
//
// It does what an editor would, through the gateway and nothing else: signs in, uploads one picture per recipe
// through Media's real pipeline (scanned, rendered, announced to Recipes by event), creates each recipe as a draft
// and publishes it. It never touches a database, never reads a secret, and needs an account that already holds the
// Editor role — see README.md for how to make one. Run it again and it publishes what an earlier run left as a
// draft and skips what is already published.
//
//   PANTRYCOOKS_EDITOR_EMAIL=... PANTRYCOOKS_EDITOR_PASSWORD=... node tools/recipe-seed/seed.mjs https://localhost:7100
//
// Development only: it refuses any gateway that is not on this machine, and only there does it accept the
// development certificate Node does not trust.

import http from 'node:http';
import https from 'node:https';
import { pathToFileURL } from 'node:url';
import { deflateSync } from 'node:zlib';

import { SEED_RECIPES } from './recipes.mjs';

const LOCAL_HOSTS = new Set(['localhost', '127.0.0.1', '[::1]']);

// ---------------------------------------------------------------------------------------------------------------
// A browser at the gateway: a cookie jar and the antiforgery token, as the signed-in app keeps them.
// ---------------------------------------------------------------------------------------------------------------

class Browser {
  constructor(base) {
    this.base = new URL(base);
    this.cookies = new Map();
    this.requestToken = null;
    this.agent =
      this.base.protocol === 'https:' ? new https.Agent({ rejectUnauthorized: false, keepAlive: true }) : undefined;
  }

  send(method, path, { body, contentType, headers = {} } = {}) {
    const url = new URL(path, this.base);
    const client = url.protocol === 'https:' ? https : http;
    const cookie = [...this.cookies].map(([name, value]) => `${name}=${value}`).join('; ');
    return new Promise((resolve, reject) => {
      const request = client.request(
        url,
        {
          method,
          agent: this.agent,
          headers: {
            accept: 'application/json',
            ...(cookie ? { cookie } : {}),
            ...(contentType ? { 'content-type': contentType } : {}),
            ...(body ? { 'content-length': Buffer.byteLength(body) } : {}),
            ...headers,
          },
        },
        (response) => {
          for (const header of response.headers['set-cookie'] ?? []) {
            const [pair] = header.split(';');
            const at = pair.indexOf('=');
            const name = pair.slice(0, at).trim();
            const value = pair.slice(at + 1).trim();
            if (value === '' || /expires=thu, 01 jan 1970/i.test(header)) this.cookies.delete(name);
            else this.cookies.set(name, value);
          }
          const chunks = [];
          response.on('data', (chunk) => chunks.push(chunk));
          response.on('end', () => {
            const text = Buffer.concat(chunks).toString('utf8');
            let json = null;
            try {
              json = text ? JSON.parse(text) : null;
            } catch {
              json = null;
            }
            resolve({ status: response.statusCode ?? 0, json, text });
          });
        },
      );
      request.on('error', reject);
      if (body) request.write(body);
      request.end();
    });
  }

  async token() {
    if (!this.requestToken) {
      const answer = await this.send('GET', '/bff/antiforgery');
      if (answer.status !== 200 || typeof answer.json?.requestToken !== 'string')
        throw new Error(`The gateway gave no antiforgery token (${answer.status}).`);
      this.requestToken = answer.json.requestToken;
    }
    return this.requestToken;
  }

  get(path) {
    return this.send('GET', path);
  }

  async post(path, value, method = 'POST') {
    const answer = await this.send(method, path, {
      body: JSON.stringify(value),
      contentType: 'application/json',
      headers: { 'x-xsrf-token': await this.token() },
    });
    // A sign-in changes who the token is bound to; the next unsafe request fetches a fresh one.
    if (path.startsWith('/bff/sign-')) this.requestToken = null;
    return answer;
  }

  async postForm(path, form) {
    return this.send('POST', path, {
      body: form.body,
      contentType: form.contentType,
      headers: { 'x-xsrf-token': await this.token() },
    });
  }
}

/** A multipart form, as a browser sends an upload. */
function multipart(fields, file) {
  const boundary = `----pantrycooks-seed-${Date.now().toString(16)}`;
  const parts = [];
  for (const [name, value] of Object.entries(fields)) {
    parts.push(Buffer.from(`--${boundary}\r\nContent-Disposition: form-data; name="${name}"\r\n\r\n${value}\r\n`));
  }
  parts.push(
    Buffer.from(
      `--${boundary}\r\nContent-Disposition: form-data; name="file"; filename="${file.name}"\r\nContent-Type: ${file.type}\r\n\r\n`,
    ),
    file.bytes,
    Buffer.from(`\r\n--${boundary}--\r\n`),
  );
  return { body: Buffer.concat(parts), contentType: `multipart/form-data; boundary=${boundary}` };
}

// ---------------------------------------------------------------------------------------------------------------
// A picture: a plate of round shapes drawn in code and written as a PNG, so the seed needs no image library and no
// photograph anyone holds rights in. 1600 by 1200, over the 50,000 pixels Google asks of a recipe's image.
// ---------------------------------------------------------------------------------------------------------------

const CRC_TABLE = Array.from({ length: 256 }, (_, n) => {
  let c = n;
  for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
  return c >>> 0;
});

function crc32(bytes) {
  let c = 0xffffffff;
  for (const byte of bytes) c = CRC_TABLE[(c ^ byte) & 0xff] ^ (c >>> 8);
  return (c ^ 0xffffffff) >>> 0;
}

function chunk(type, data) {
  const length = Buffer.alloc(4);
  length.writeUInt32BE(data.length);
  const typed = Buffer.concat([Buffer.from(type, 'ascii'), data]);
  const crc = Buffer.alloc(4);
  crc.writeUInt32BE(crc32(typed));
  return Buffer.concat([length, typed, crc]);
}

export function drawPicture({ background, plate, food }, width = 1600, height = 1200) {
  const pixels = Buffer.alloc(height * (width * 3 + 1));
  const cx = width / 2;
  const cy = height / 2;
  const plateRadius = height * 0.42;
  // Five portions around the plate, each its own colour, and a sixth in the middle.
  const portions = food.map((colour, i) => {
    const angle = (i / food.length) * Math.PI * 2;
    return { x: cx + Math.cos(angle) * plateRadius * 0.5, y: cy + Math.sin(angle) * plateRadius * 0.5, r: plateRadius * 0.27, colour };
  });
  portions.push({ x: cx, y: cy, r: plateRadius * 0.22, colour: food[0] });

  for (let y = 0; y < height; y++) {
    const row = y * (width * 3 + 1);
    pixels[row] = 0; // no filter
    for (let x = 0; x < width; x++) {
      let colour = background;
      const fromCentre = Math.hypot(x - cx, y - cy);
      if (fromCentre < plateRadius) colour = plate;
      if (fromCentre < plateRadius && fromCentre > plateRadius * 0.93) colour = plate.map((v) => v - 18);
      for (const p of portions) if (Math.hypot(x - p.x, y - p.y) < p.r) colour = p.colour;
      const at = row + 1 + x * 3;
      pixels[at] = colour[0];
      pixels[at + 1] = colour[1];
      pixels[at + 2] = colour[2];
    }
  }

  const header = Buffer.alloc(13);
  header.writeUInt32BE(width, 0);
  header.writeUInt32BE(height, 4);
  header[8] = 8; // bit depth
  header[9] = 2; // truecolour
  return Buffer.concat([
    Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
    chunk('IHDR', header),
    chunk('IDAT', deflateSync(pixels, { level: 9 })),
    chunk('IEND', Buffer.alloc(0)),
  ]);
}

// ---------------------------------------------------------------------------------------------------------------
// The editor's work.
// ---------------------------------------------------------------------------------------------------------------

const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

/** Asks until `attempt` answers something other than undefined, or the time is up. */
async function eventually(what, attempt, { within = 240_000, every = 2_000 } = {}) {
  const until = Date.now() + within;
  for (;;) {
    const value = await attempt();
    if (value !== undefined) return value;
    if (Date.now() > until) throw new Error(`Gave up waiting for ${what}.`);
    await sleep(every);
  }
}

const problemCode = (answer) => (typeof answer.json?.code === 'string' ? answer.json.code : `HTTP ${answer.status}`);

async function uploadPicture(editor, picture) {
  const bytes = drawPicture(picture);
  // The scanner loads its signatures on a cold start, and an upload is refused with a 503 until it can look.
  const id = await eventually('the scanner to accept the picture', async () => {
    const answer = await editor.postForm(
      '/api/v1/media/uploads',
      multipart(
        { purpose: 'recipe-photo', altText: picture.altText, rightsHolder: 'PantryCooks', attribution: 'PantryCooks' },
        { name: 'seed-picture.png', type: 'image/png', bytes },
      ),
    );
    if (answer.status === 202) return answer.json.id;
    if (answer.status === 503) return undefined;
    throw new Error(`Media refused the picture: ${problemCode(answer)}.`);
  });

  await eventually('the picture to be rendered', async () => {
    const answer = await editor.get(`/api/v1/media/assets/${id}`);
    const status = answer.json?.status;
    if (status === 'ready') return true;
    if (status === 'rejected') throw new Error(`Media could not render the picture (${status}).`);
    return undefined;
  });
  return id;
}

/** An earlier run's draft of this recipe, by its exact slug, or null. */
async function existingDraft(editor, slug) {
  const answer = await editor.get(`/api/v1/admin/recipes?q=${encodeURIComponent(slug)}&status=draft`);
  if (answer.status !== 200) throw new Error(`Could not list the editors' drafts: ${problemCode(answer)}.`);
  return answer.json.items.find((item) => item.slug === slug) ?? null;
}

async function createDraft(editor, request, heroPictureAssetId) {
  return eventually('Recipes to accept the recipe', async () => {
    const answer = await editor.post('/api/v1/admin/recipes', { ...request, heroPictureAssetId });
    if (answer.status === 201) return answer.json;
    const code = problemCode(answer);
    // The picture reaches Recipes' projection by Media.MediaReady over the bus, and the taxonomy terms by Catalog's
    // events or Recipes' backfill: both are eventually there, so both refusals are waited out.
    if (code === 'recipes.recipe.picture_not_ready.conflict') return undefined;
    if (code === 'recipes.recipe.invalid' && Object.keys(answer.json?.errors ?? {}).every((k) => k.startsWith('taxonomy.')))
      return undefined;
    throw new Error(`Recipes refused "${request.title}": ${code} ${JSON.stringify(answer.json?.errors ?? {})}`);
  });
}

async function seed(gateway, email, password) {
  const editor = new Browser(gateway);
  const signedIn = await editor.post('/bff/sign-in', { email, password });
  if (signedIn.status !== 200) throw new Error(`Sign-in was refused: ${problemCode(signedIn)}.`);

  const probe = await editor.get('/api/v1/admin/recipes?limit=1');
  if (probe.status === 403 || probe.status === 404)
    throw new Error(`${email} does not hold the Editor role. README.md says how to grant it.`);

  for (const { request, picture } of SEED_RECIPES) {
    const page = new URL(`/recipes/${request.slug}`, gateway).href;
    const published = await editor.get(`/api/v1/recipes/${request.slug}`);
    if (published.status === 200) {
      console.log(`already published  ${page}`);
      continue;
    }

    let draft = await existingDraft(editor, request.slug);
    if (draft) {
      draft = (await editor.get(`/api/v1/admin/recipes/${draft.id}`)).json;
    } else {
      const assetId = await uploadPicture(editor, picture);
      draft = await createDraft(editor, request, assetId);
    }

    const publish = await editor.post(`/api/v1/admin/recipes/${draft.id}/publish`, { version: draft.version });
    if (publish.status !== 200) throw new Error(`Publishing "${request.title}" was refused: ${problemCode(publish)}.`);
    console.log(`published          ${page}`);
  }
}

const isMain = process.argv[1] !== undefined && import.meta.url === pathToFileURL(process.argv[1]).href;
if (isMain) {
  const gateway = process.argv[2];
  const email = process.env.PANTRYCOOKS_EDITOR_EMAIL;
  const password = process.env.PANTRYCOOKS_EDITOR_PASSWORD;
  if (!gateway || !email || !password) {
    console.error(
      'Usage: PANTRYCOOKS_EDITOR_EMAIL=… PANTRYCOOKS_EDITOR_PASSWORD=… node tools/recipe-seed/seed.mjs <gateway URL>',
    );
    process.exit(2);
  }
  if (!LOCAL_HOSTS.has(new URL(gateway).hostname)) {
    console.error('The seed is for a local run only: give it the gateway on this machine.');
    process.exit(2);
  }
  seed(gateway, email, password).catch((error) => {
    console.error(error.message);
    process.exit(1);
  });
}
