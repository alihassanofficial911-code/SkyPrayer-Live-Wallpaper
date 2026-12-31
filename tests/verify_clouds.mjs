import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const projectRoot = path.resolve(__dirname, '..');
const uiRoot = path.join(projectRoot, 'ui');
const outDir = __dirname;

const MIME = {
    '.html': 'text/html; charset=utf-8',
    '.js': 'application/javascript; charset=utf-8',
    '.mjs': 'application/javascript; charset=utf-8',
    '.css': 'text/css; charset=utf-8',
    '.jpg': 'image/jpeg',
    '.jpeg': 'image/jpeg',
    '.png': 'image/png',
    '.svg': 'image/svg+xml',
    '.json': 'application/json; charset=utf-8'
};

function startStaticServer() {
    return new Promise((resolve) => {
        const server = http.createServer((req, res) => {
            const urlPath = decodeURIComponent((req.url || '/').split('?')[0]);
            if (urlPath === '/favicon.ico') {
                res.writeHead(204);
                res.end();
                return;
            }
            const rel = urlPath === '/' ? 'index.html' : urlPath.replace(/^\/+/, '');
            const full = path.normalize(path.join(uiRoot, rel));
            if (!full.startsWith(uiRoot) || !fs.existsSync(full) || fs.statSync(full).isDirectory()) {
                res.writeHead(404);
                res.end('Not found');
                return;
            }
            const ext = path.extname(full).toLowerCase();
            res.writeHead(200, { 'Content-Type': MIME[ext] || 'application/octet-stream' });
            fs.createReadStream(full).pipe(res);
        });
        server.listen(0, '127.0.0.1', () => {
            const addr = server.address();
            resolve({ server, port: addr.port });
        });
    });
}

function findChrome() {
    const candidates = [
        process.env.CHROME_EXE,
        'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe',
        'C:\\Program Files (x86)\\Google\\Chrome\\Application\\chrome.exe',
        'C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe',
        'C:\\Program Files\\Microsoft\\Edge\\Application\\msedge.exe'
    ].filter(Boolean);
    for (const c of candidates) {
        if (fs.existsSync(c)) return c;
    }
    throw new Error('Chrome or Edge executable not found.');
}

class CdpClient {
    constructor(wsUrl) {
        this.ws = new WebSocket(wsUrl);
        this.nextId = 1;
        this.pending = new Map();
        this.events = [];
        this.ready = new Promise((resolve, reject) => {
            this.ws.addEventListener('open', resolve);
            this.ws.addEventListener('error', reject);
        });
        this.ws.addEventListener('message', (ev) => {
            const msg = JSON.parse(ev.data);
            if (msg.id && this.pending.has(msg.id)) {
                const { resolve, reject } = this.pending.get(msg.id);
                this.pending.delete(msg.id);
                if (msg.error) reject(new Error(JSON.stringify(msg.error)));
                else resolve(msg.result);
            } else if (msg.method) {
                this.events.push(msg);
            }
        });
    }
    async send(method, params = {}) {
        await this.ready;
        const id = this.nextId++;
        return new Promise((resolve, reject) => {
            this.pending.set(id, { resolve, reject });
            this.ws.send(JSON.stringify({ id, method, params }));
        });
    }
    close() {
        try { this.ws.close(); } catch (_) {}
    }
}

const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

const SCENES = [
    {
        name: 'verify_a_golden_hour_partly_cloudy',
        label: '4:48 PM Golden Hour Partly Cloudy',
        state: {
            lat: 30.0444, lon: 31.2357,
            cloudCover: 45, cloudCoverLow: 42, cloudCoverMid: 45, cloudCoverHigh: 35,
            weatherCode: 2, windSpeed: 10, visibility: 18000,
            preview: {
                sunAltDeg: 4.5, sunAzDeg: 242,
                cloudCover: 45, cloudCoverLow: 42, cloudCoverMid: 45, cloudCoverHigh: 35,
                weatherCode: 2, windSpeed: 10, visibility: 18000, moonVisible: false
            }
        },
        waitTicksMs: 1200
    },
    {
        name: 'verify_b_midday_overcast',
        label: 'Midday Overcast',
        state: {
            cloudCover: 92, cloudCoverLow: 82, cloudCoverMid: 88, cloudCoverHigh: 80,
            weatherCode: 3, windSpeed: 14, visibility: 12000,
            preview: {
                sunAltDeg: 38, sunAzDeg: 180,
                cloudCover: 92, cloudCoverLow: 82, cloudCoverMid: 88, cloudCoverHigh: 80,
                weatherCode: 3, windSpeed: 14, visibility: 12000, moonVisible: false
            }
        },
        waitTicksMs: 400
    },
    {
        name: 'verify_c_dusk_overcast',
        label: '5:55 PM Dusk Overcast',
        state: {
            cloudCover: 88, cloudCoverLow: 76, cloudCoverMid: 84, cloudCoverHigh: 78,
            weatherCode: 3, windSpeed: 12, visibility: 14000,
            preview: {
                sunAltDeg: -3.0, sunAzDeg: 255,
                cloudCover: 88, cloudCoverLow: 76, cloudCoverMid: 84, cloudCoverHigh: 78,
                weatherCode: 3, windSpeed: 12, visibility: 14000, moonVisible: false
            }
        },
        waitTicksMs: 400
    },
    {
        name: 'verify_d1_night_full_moon_partly_cloudy',
        label: 'Night Full Moon Partly Cloudy',
        state: {
            cloudCover: 52, cloudCoverLow: 38, cloudCoverMid: 48, cloudCoverHigh: 40,
            weatherCode: 2, windSpeed: 10, visibility: 20000,
            preview: {
                sunAltDeg: -22, sunAzDeg: 0,
                cloudCover: 52, cloudCoverLow: 38, cloudCoverMid: 48, cloudCoverHigh: 40,
                weatherCode: 2, windSpeed: 10, visibility: 20000,
                moonVisible: true, moonAltDeg: 42, moonAzDeg: 180, moonFraction: 0.99, moonPhase: 0.50, moonAngle: 0
            }
        },
        waitTicksMs: 600
    },
    {
        name: 'verify_d2_night_full_moon_overcast',
        label: 'Night Full Moon Overcast',
        state: {
            cloudCover: 92, cloudCoverLow: 84, cloudCoverMid: 88, cloudCoverHigh: 80,
            weatherCode: 3, windSpeed: 12, visibility: 14000,
            preview: {
                sunAltDeg: -22, sunAzDeg: 0,
                cloudCover: 92, cloudCoverLow: 84, cloudCoverMid: 88, cloudCoverHigh: 80,
                weatherCode: 3, windSpeed: 12, visibility: 14000,
                moonVisible: true, moonAltDeg: 42, moonAzDeg: 180, moonFraction: 0.99, moonPhase: 0.50, moonAngle: 0
            }
        },
        waitTicksMs: 400
    }
];

async function main() {
    const chromeExe = findChrome();
    const { server, port } = await startStaticServer();
    const userDataDir = fs.mkdtempSync(path.join(projectRoot, 'obj', 'cdp-profile-'));
    const debugPort = 9222 + Math.floor(Math.random() * 500);

    const proc = spawn(chromeExe, [
        '--headless=new',
        '--disable-gpu-sandbox',
        '--use-gl=angle',
        '--use-angle=swiftshader',
        '--enable-webgl',
        '--ignore-gpu-blocklist',
        `--remote-debugging-port=${debugPort}`,
        `--user-data-dir=${userDataDir}`,
        '--window-size=1280,720',
        'about:blank'
    ], { stdio: 'ignore' });

    let cdp = null;
    try {
        let targets = null;
        for (let i = 0; i < 40; i++) {
            try {
                const res = await fetch(`http://127.0.0.1:${debugPort}/json/list`);
                targets = await res.json();
                if (Array.isArray(targets) && targets.length > 0) break;
            } catch (_) {}
            await sleep(150);
        }
        if (!targets || !targets[0]?.webSocketDebuggerUrl) {
            throw new Error('Failed to connect to headless Chrome CDP');
        }

        cdp = new CdpClient(targets[0].webSocketDebuggerUrl);
        await cdp.send('Page.enable');
        await cdp.send('Runtime.enable');
        await cdp.send('Log.enable');
        await cdp.send('Emulation.setDeviceMetricsOverride', {
            width: 1280,
            height: 720,
            deviceScaleFactor: 1,
            mobile: false
        });

        await cdp.send('Page.navigate', { url: `http://127.0.0.1:${port}/index.html` });
        await sleep(1500);

        const backendRes = await cdp.send('Runtime.evaluate', {
            expression: 'window.SkyEngine ? window.SkyEngine.getBackend() : "missing"',
            returnByValue: true
        });
        console.log('Render backend:', backendRes.result?.value);
        if (backendRes.result?.value !== 'webgl') {
            throw new Error(`Expected WebGL backend, got ${backendRes.result?.value}`);
        }

        for (const s of SCENES) {
            const expr = `(() => {
                window.SkyEngine.updateState(${JSON.stringify(s.state)});
                window.SkyEngine.renderOnce();
                return window.SkyEngine.getBackend();
            })()`;
            await cdp.send('Runtime.evaluate', { expression: expr, returnByValue: true });
            await sleep(s.waitTicksMs);
            await cdp.send('Runtime.evaluate', { expression: 'window.SkyEngine.renderOnce();', returnByValue: true });
            await sleep(150);
            const shot = await cdp.send('Page.captureScreenshot', { format: 'png' });
            const outPath = path.join(outDir, `${s.name}.png`);
            fs.writeFileSync(outPath, Buffer.from(shot.data, 'base64'));
            console.log(`[SAVED] ${s.label} -> ${outPath}`);
        }

        const errors = cdp.events.filter((e) =>
            (e.method === 'Runtime.exceptionThrown') ||
            (e.method === 'Log.entryAdded' && e.params?.entry?.level === 'error') ||
            (e.method === 'Runtime.consoleAPICalled' && e.params?.type === 'error')
        );
        console.log('Console/Runtime errors:', errors.length);
        if (errors.length > 0) {
            console.error(JSON.stringify(errors, null, 2));
            process.exitCode = 1;
        }
    } finally {
        if (cdp) cdp.close();
        try { proc.kill('SIGKILL'); } catch (_) {}
        server.close();
        await sleep(300);
        try { fs.rmSync(userDataDir, { recursive: true, force: true }); } catch (_) {}
    }
}

main().catch((err) => {
    console.error(err);
    process.exit(1);
});
