// Renders the ThixPdf logo (branding/*.svg) into every file the app, its packages, ThixLauncher and the MatCloud need,
// with Playwright's headless shell.
//
//   cd tools && npm install && node render-icons.js [--preview <file.png>]
//
// Detail levels (see branding/README.md):
//   16-32 px   logo-small.svg            full-bleed tile in one colour, the page with the signature only
//   48+ px     logo-icon.svg             the tile with the page, the highlighted line and the signature
//   tray       logo-tray.svg             one colour, no tile (macOS template image)
//   cloud      logo-cloud.svg            full-bleed tile with a cloud badge (home screen icons, maskable)
//   document   logo-document.svg         the file icon of .pdf files (logo-document-small.svg at 16-32 px)
//   full       logo-full.svg             icon + word mark "ThixPdf"
// Output:
//   branding/png/thixpdf-<size>.png                    app icon 16 … 1024
//   branding/png/thixpdf-mac-<size>.png                macOS app icon with Apple's margin (the .icns is built from them)
//   branding/png/thixpdf-document-<size>.png           file icon 16 … 1024 (and -document-mac-<size> for the .icns)
//   branding/png/thixpdf-cloud-<size>.png              MatCloud / home screen tile (180, 192, 512)
//   branding/png/thixpdf-tray-44.png, thixpdf-full.png
//   branding/png/launcher-thixpdf.png                  256 px tile for ThixLauncher's catalog
//   src/ThixPdf/Assets/{thixpdf.ico, thixpdf-document.ico, tray-windows.ico, tray-macos.png, logo-256.png, logo-64.png}
// --preview <file>: one sheet with every size on a light and a dark surface (plus the pixels of the small sizes enlarged
// and, when ThixGate and ThixOffice are checked out next to this repository, their icons for comparison) – to LOOK at.
'use strict';

const fs = require('fs');
const path = require('path');
const { chromium } = require('playwright-core');

const root = path.resolve(__dirname, '..');
const branding = path.join(root, 'branding');
const pngDir = path.join(branding, 'png');
const appAssets = path.join(root, 'src', 'ThixPdf', 'Assets');

const svg = (name) => fs.readFileSync(path.join(branding, name), 'utf8');

// An SVG drawn at a size, optionally scaled inside the canvas (macOS icons keep a margin around the tile).
function sized(source, width, height = width) {
  return source
    .replace(/<svg([^>]*?)\swidth="[^"]*"/, '<svg$1')
    .replace(/<svg([^>]*?)\sheight="[^"]*"/, '<svg$1')
    .replace('<svg', `<svg width="${width}" height="${height}"`);
}

function page(source, size, scale = 1) {
  const inner = Math.round(size * scale);
  const offset = (size - inner) / 2;
  return `<!doctype html><html><head><style>html,body{margin:0;padding:0;background:transparent}` +
    `div{position:absolute;left:${offset}px;top:${offset}px;width:${inner}px;height:${inner}px}svg{display:block}</style></head>` +
    `<body><div>${sized(source, inner)}</div></body></html>`;
}

async function renderHtml(browser, html, width, height, transparent = true) {
  const context = await browser.newContext({ viewport: { width, height }, deviceScaleFactor: 1 });
  const tab = await context.newPage();
  await tab.setContent(html);
  await tab.waitForTimeout(100);
  const bytes = await tab.screenshot({ omitBackground: transparent, clip: { x: 0, y: 0, width, height } });
  await context.close();
  return bytes;
}

const render = (browser, source, size, scale = 1) => renderHtml(browser, page(source, size, scale), size, size);

// ICO with PNG entries (Windows Vista and later).
function ico(images) {
  const header = Buffer.alloc(6 + 16 * images.length);
  header.writeUInt16LE(0, 0);
  header.writeUInt16LE(1, 2);
  header.writeUInt16LE(images.length, 4);
  let offset = header.length;
  images.forEach(({ size, bytes }, i) => {
    const at = 6 + 16 * i;
    header.writeUInt8(size >= 256 ? 0 : size, at);
    header.writeUInt8(size >= 256 ? 0 : size, at + 1);
    header.writeUInt8(0, at + 2);
    header.writeUInt8(0, at + 3);
    header.writeUInt16LE(1, at + 4);
    header.writeUInt16LE(32, at + 6);
    header.writeUInt32LE(bytes.length, at + 8);
    header.writeUInt32LE(offset, at + 12);
    offset += bytes.length;
  });
  return Buffer.concat([header, ...images.map((image) => image.bytes)]);
}

const appSizes = [16, 20, 24, 32, 40, 48, 64, 128, 256, 512, 1024];
const macSizes = [16, 32, 64, 128, 256, 512, 1024];
const icoSizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];
const traySizes = [16, 20, 24, 32];
const fullSize = { width: 720, height: 200 };

function levels() {
  const icon = svg('logo-icon.svg');
  const small = svg('logo-small.svg');
  const documentIcon = svg('logo-document.svg');
  const documentSmall = svg('logo-document-small.svg');
  return {
    icon, small, documentIcon, documentSmall,
    tray: svg('logo-tray.svg'),
    cloud: svg('logo-cloud.svg'),
    full: svg('logo-full.svg'),
    forSize: (size) => (size <= 32 ? small : icon),
    documentForSize: (size) => (size <= 32 ? documentSmall : documentIcon),
  };
}

async function renderAll(browser) {
  for (const dir of [pngDir, appAssets]) fs.mkdirSync(dir, { recursive: true });
  const logo = levels();
  const write = (dir, name, bytes) => fs.writeFileSync(path.join(dir, name), bytes);

  // App icon in every size, and the macOS variant: the tile keeps Apple's margin (0.92 of 224/256 = 824 of 1024).
  const bySize = {};
  for (const size of appSizes) {
    bySize[size] = await render(browser, logo.forSize(size), size);
    write(pngDir, `thixpdf-${size}.png`, bySize[size]);
  }
  for (const size of macSizes) {
    write(pngDir, `thixpdf-mac-${size}.png`, await render(browser, logo.forSize(size), size, 0.92));
  }

  // File icon of .pdf files.
  const documentBySize = {};
  for (const size of appSizes) {
    documentBySize[size] = await render(browser, logo.documentForSize(size), size);
    write(pngDir, `thixpdf-document-${size}.png`, documentBySize[size]);
  }
  for (const size of macSizes) {
    write(pngDir, `thixpdf-document-mac-${size}.png`, await render(browser, logo.documentForSize(size), size, 0.92));
  }

  // The full-bleed tile with the cloud (MatCloud, home screen icons, maskable).
  for (const size of [180, 192, 512]) {
    write(pngDir, `thixpdf-cloud-${size}.png`, await render(browser, logo.cloud, size));
  }

  // Tray: Windows uses the small colour icon (it reads on light and dark task bars, like ThixGate),
  // macOS the template glyph (black + alpha, 22 pt menu bar at 2x).
  const trayMac = await render(browser, logo.tray, 44, 0.82);
  write(pngDir, 'thixpdf-tray-44.png', trayMac);

  write(pngDir, 'thixpdf-full.png', await renderHtml(browser,
    `<!doctype html><html><body style="margin:0;background:transparent">${sized(logo.full, fullSize.width, fullSize.height)}</body></html>`,
    fullSize.width, fullSize.height));

  // ThixLauncher's catalog.
  write(pngDir, 'launcher-thixpdf.png', bySize[256]);

  // The app's assets.
  write(appAssets, 'thixpdf.ico', ico(icoSizes.map((size) => ({ size, bytes: bySize[size] }))));
  write(appAssets, 'thixpdf-document.ico', ico(icoSizes.map((size) => ({ size, bytes: documentBySize[size] }))));
  write(appAssets, 'tray-windows.ico', ico(traySizes.map((size) => ({ size, bytes: bySize[size] }))));
  write(appAssets, 'tray-macos.png', trayMac);
  write(appAssets, 'logo-256.png', bySize[256]);
  write(appAssets, 'logo-64.png', bySize[64]);

  console.log('Icons written to', path.relative(root, pngDir), 'and', path.relative(root, appAssets));
}

// One sheet: every size on a light and a dark surface, the pixels of the small sizes enlarged, and the neighbours.
async function preview(browser, target) {
  const logo = levels();
  let instance = 0;
  // Every SVG of the sheet gets its own ids: gradients of the same name in one page would all take the first one.
  const unique = (source) => {
    instance += 1;
    return source.replace(/id="([^"]+)"/g, `id="p${instance}-$1"`).replace(/url\(#([^)]+)\)/g, `url(#p${instance}-$1)`);
  };
  const cell = (source, size, label = size) =>
    `<div class="c"><div style="width:${size}px;height:${size}px">${unique(sized(source, size))}</div><span>${label}</span></div>`;
  const white = (source) => source.replace(/#000000/g, '#FFFFFF');
  const row = (background, color, dark) => {
    const icons = [16, 20, 24, 32, 40, 48, 64, 128, 256].map((size) => cell(logo.forSize(size), size)).join('');
    const documents = [16, 20, 24, 32, 48, 64, 128].map((size) => cell(logo.documentForSize(size), size)).join('');
    const tray = [16, 20, 22].map((size) => cell(dark ? white(logo.tray) : logo.tray, size, `tray ${size}`)).join('');
    return `<div class="r" style="background:${background};color:${color}">${icons}<div class="g"></div>${documents}` +
      `<div class="g"></div>${tray}</div>`;
  };

  // The small sizes as the screen draws them, every pixel enlarged four times.
  const zoomed = async (source, size) => {
    const bytes = await render(browser, source, size);
    return `<div class="c"><img src="data:image/png;base64,${bytes.toString('base64')}" style="width:${size * 4}px;height:${size * 4}px"><span>${size} ×4</span></div>`;
  };
  const zoomRow = async (background, color, dark) => {
    const cells = [];
    for (const size of [16, 20, 24, 32]) cells.push(await zoomed(logo.forSize(size), size));
    for (const size of [16, 24, 32]) cells.push(await zoomed(logo.documentForSize(size), size));
    for (const size of [16, 22]) cells.push(await zoomed(dark ? white(logo.tray) : logo.tray, size));
    return `<div class="r" style="background:${background};color:${color}">${cells.join('')}</div>`;
  };

  // The neighbours in the family, when checked out next to this repository.
  const sibling = (...parts) => {
    const file = path.join(root, '..', ...parts);
    return fs.existsSync(file) ? fs.readFileSync(file, 'utf8') : null;
  };
  const family = [
    ['ThixGate', sibling('ThixGate', 'branding', 'logo-small.svg'), sibling('ThixGate', 'branding', 'logo-icon.svg')],
    ['ThixWrite', sibling('ThixOffice', 'branding', 'thixwrite', 'logo-small.svg'), sibling('ThixOffice', 'branding', 'thixwrite', 'logo-icon.svg')],
    ['ThixShow', sibling('ThixOffice', 'branding', 'thixshow', 'logo-small.svg'), sibling('ThixOffice', 'branding', 'thixshow', 'logo-icon.svg')],
    ['ThixPdf', logo.small, logo.icon],
  ].filter(([, small, icon]) => small && icon);
  const familyRow = (background, color) => `<div class="r" style="background:${background};color:${color}">` +
    family.map(([name, small, icon]) => [16, 24, 32].map((size) => cell(small, size, size === 16 ? name : size)).join('') +
      [64, 128].map((size) => cell(icon, size)).join('') + '<div class="g"></div>').join('') + '</div>';

  const html = `<!doctype html><html><head><style>
    body{margin:0;font:11px Segoe UI,sans-serif;background:#fff}
    .r{display:flex;align-items:flex-end;gap:18px;padding:16px 20px}
    .c{display:flex;flex-direction:column;align-items:center;gap:4px;white-space:nowrap}
    .c div svg,.c img{display:block}
    .c img{image-rendering:pixelated}
    .g{width:24px}
    .fs{display:flex;align-items:center;gap:30px;padding:16px 20px;background:#fff}
    .fs svg{display:block}
  </style></head><body>
    ${row('#F3F4F6', '#555', false)}
    ${row('#1F2329', '#AAA', true)}
    ${await zoomRow('#F3F4F6', '#555', false)}
    ${await zoomRow('#1F2329', '#AAA', true)}
    <div class="fs">
      ${cell(logo.cloud, 192, 'cloud 192')}
      ${cell(logo.icon, 128, 'icon 128')}
      <div class="c"><div style="width:128px;height:128px;display:flex;align-items:center;justify-content:center">${unique(sized(logo.icon, 118))}</div><span>mac 128 (0.92)</span></div>
      ${cell(logo.documentIcon, 128, 'document 128')}
      <div>${unique(sized(logo.full, 540, 150))}</div>
    </div>
    ${family.length > 1 ? familyRow('#F3F4F6', '#555') + familyRow('#1F2329', '#AAA') : ''}
  </body></html>`;
  // The sheet takes the size of its content.
  const context = await browser.newContext({ viewport: { width: 1600, height: 1000 }, deviceScaleFactor: 1 });
  const tab = await context.newPage();
  await tab.setContent(html.replace('<body>', '<body style="display:inline-block;min-width:1600px">'));
  await tab.waitForTimeout(100);
  const { width, height } = await tab.evaluate(() => ({ width: document.body.scrollWidth, height: document.body.scrollHeight }));
  await tab.setViewportSize({ width, height });
  fs.writeFileSync(target, await tab.screenshot({ clip: { x: 0, y: 0, width, height } }));
  await context.close();
  console.log('Preview written to', target);
}

(async () => {
  const browser = await chromium.launch({ ...__launchTarget('msedge'), headless: true });
  try {
    const previewAt = process.argv.indexOf('--preview');
    if (previewAt >= 0) {
      await preview(browser, path.resolve(process.argv[previewAt + 1]));
      return;
    }

    await renderAll(browser);
  } finally {
    await browser.close();
  }
})().catch((error) => {
  console.error(error);
  process.exit(1);
});

// Never Edge or Chrome on Windows: Playwright gives every launch a fresh profile, and each such start
// counts as a failed Windows sign-in (ten lock the account). There Playwright's own headless shell
// (npx playwright-core install chromium-headless-shell); elsewhere (CI on Linux) the channel stays as it was.
function __launchTarget(channel) {
  if (process.platform !== 'win32') return channel ? { channel } : {};
  const fs = process.getBuiltinModule('fs'), path = process.getBuiltinModule('path');
  const custom = process.env.PLAYWRIGHT_BROWSERS_PATH;
  const root = custom && custom !== '0' ? custom : path.join(process.env.LOCALAPPDATA || '', 'ms-playwright');
  const shells = fs.existsSync(root) ? fs.readdirSync(root).filter(d => d.startsWith('chromium_headless_shell-')) : [];
  shells.sort((a, b) => Number(b.split('-')[1]) - Number(a.split('-')[1]));
  for (const d of shells) {
    const exe = path.join(root, d, 'chrome-headless-shell-win64', 'chrome-headless-shell.exe');
    if (fs.existsSync(exe)) return { executablePath: exe };
  }
  throw new Error(`No Playwright headless shell under ${root}: run "npx playwright-core install chromium-headless-shell" (never Edge or Chrome on Windows).`);
}
