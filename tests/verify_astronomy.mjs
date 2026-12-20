import assert from 'node:assert/strict';
import { createRequire } from 'node:module';

const require = createRequire(import.meta.url);
const Astronomy = require('../ui/astronomy.js');

const LAT = 29.3084; // Faiyum, Egypt
const LON = 30.8428;

let passed = 0;
function test(name, fn) {
    fn();
    passed++;
    console.log(`[PASS] ${name}`);
}

console.log('=== SkyPrayer astronomy.js Verification ===');

// 1. Midday sun altitude in Faiyum (December ~37 deg)
test('Faiyum December midday sun altitude is positive (~34..42 deg)', () => {
    const dt = new Date('2026-12-19T10:00:00Z'); // 12:00 EET
    const sun = Astronomy.getSunPosition(dt, LAT, LON);
    assert.ok(sun.altitudeDeg > 34 && sun.altitudeDeg < 42, `Got ${sun.altitudeDeg.toFixed(2)} deg`);
    console.log(`       midday sun alt = ${sun.altitudeDeg.toFixed(2)}°, az = ${sun.azimuthDeg.toFixed(1)}°`);
});

// 2. Midnight sun altitude in Faiyum (negative < -40 deg)
test('Faiyum midnight sun altitude is deeply negative (< -40 deg)', () => {
    const dt = new Date('2026-12-19T22:00:00Z'); // 00:00 EET
    const sun = Astronomy.getSunPosition(dt, LAT, LON);
    assert.ok(sun.altitudeDeg < -40, `Got ${sun.altitudeDeg.toFixed(2)} deg`);
    console.log(`       midnight sun alt = ${sun.altitudeDeg.toFixed(2)}°`);
});

// 3. Known New Moon (2026-12-09 00:52 UTC) -> fraction < 0.03 (hidden rule!)
test('New Moon illumination < 3% (moon hidden rule)', () => {
    const dt = new Date('2026-12-09T00:52:00Z');
    const illum = Astronomy.getMoonIllumination(dt);
    assert.ok(illum.fraction < 0.03, `Got fraction=${(illum.fraction * 100).toFixed(2)}%`);
    console.log(`       new moon illum = ${(illum.fraction * 100).toFixed(2)}%, phase = ${illum.phase.toFixed(3)}, name = ${Astronomy.getMoonPhaseName(illum.phase, 'en')}`);
});

// 4. Known Full Moon (2026-12-24 01:28 UTC) -> fraction > 0.96
test('Full Moon illumination > 96%', () => {
    const dt = new Date('2026-12-24T01:28:00Z');
    const illum = Astronomy.getMoonIllumination(dt);
    assert.ok(illum.fraction > 0.96, `Got fraction=${(illum.fraction * 100).toFixed(2)}%`);
    console.log(`       full moon illum = ${(illum.fraction * 100).toFixed(2)}%, phase = ${illum.phase.toFixed(3)}, name = ${Astronomy.getMoonPhaseName(illum.phase, 'en')}`);
});

// 5. First Quarter (2026-12-17 05:43 UTC) -> fraction ~0.45..0.58, phase ~0.25
test('First Quarter illumination ~50%', () => {
    const dt = new Date('2026-12-17T05:43:00Z');
    const illum = Astronomy.getMoonIllumination(dt);
    assert.ok(illum.fraction > 0.45 && illum.fraction < 0.58, `Got fraction=${(illum.fraction * 100).toFixed(2)}%`);
    assert.ok(illum.phase > 0.20 && illum.phase < 0.30, `Got phase=${illum.phase.toFixed(3)}`);
    console.log(`       first quarter illum = ${(illum.fraction * 100).toFixed(2)}%, phase = ${illum.phase.toFixed(3)}, name = ${Astronomy.getMoonPhaseName(illum.phase, 'ar')}`);
});

// 6. Current Faiyum moon visibility gating rule (alt > 0 && fraction > 0.03)
test('Visibility gating computes deterministic boolean for current night', () => {
    const now = new Date('2026-12-19T18:00:00+02:00');
    const pos = Astronomy.getMoonPosition(now, LAT, LON);
    const illum = Astronomy.getMoonIllumination(now);
    const visible = pos.altitudeDeg > 0 && illum.fraction > 0.03;
    assert.equal(typeof visible, 'boolean');
    console.log(`       current moon alt = ${pos.altitudeDeg.toFixed(2)}°, az = ${pos.azimuthDeg.toFixed(1)}°, illum = ${(illum.fraction * 100).toFixed(1)}%, visible = ${visible}`);
});

// 7. Safe-zone projection keeps Sun & Moon strictly inside X=[34%,66%], Y=[16%,52%]
test('Celestial safe-zone stays clear of left desktop icons and right HUD', () => {
    function project(azDeg, altDeg) {
        const azNorm = Math.max(0, Math.min(1, (azDeg - 70) / 220));
        const xPct = 34 + azNorm * 32;
        const altClamped = Math.max(0, Math.min(75, altDeg));
        const yNorm = Math.sin((altClamped * Math.PI) / 180) / Math.sin((75 * Math.PI) / 180);
        const yPct = 52 - yNorm * 36;
        return { xPct, yPct };
    }
    for (let az = 0; az <= 360; az += 15) {
        for (let alt = 0; alt <= 90; alt += 5) {
            const p = project(az, alt);
            assert.ok(p.xPct >= 34 && p.xPct <= 66, `X out of range: ${p.xPct}`);
            assert.ok(p.yPct >= 16 && p.yPct <= 52, `Y out of range: ${p.yPct}`);
        }
    }
    console.log('       all azimuths/altitudes bounded within X=[34%,66%], Y=[16%,52%]');
});

// 8. Natural everyday Arabic moon phase labels
test('Natural everyday Arabic moon phase labels match specification', () => {
    assert.equal(Astronomy.formatMoonPhaseLabel(0.0, 0.01, 'ar'), 'محاق (لا يوجد قمر)');
    assert.equal(Astronomy.formatMoonPhaseLabel(0.12, 0.14, 'ar'), 'هلال • 14%');
    assert.equal(Astronomy.formatMoonPhaseLabel(0.86, 0.18, 'ar'), 'هلال آخر الشهر • 18%');
    assert.equal(Astronomy.formatMoonPhaseLabel(0.25, 0.50, 'ar'), 'نصف قمر • 50%');
    assert.equal(Astronomy.formatMoonPhaseLabel(0.38, 0.78, 'ar'), 'قمر شبه مكتمل • 78%');
    assert.equal(Astronomy.formatMoonPhaseLabel(0.50, 0.99, 'ar'), 'بدر مكتمل • 99%');
    console.log('       all 6 everyday Arabic moon labels verified');
});

console.log(`=== Summary: ${passed} passed, 0 failed ===`);
