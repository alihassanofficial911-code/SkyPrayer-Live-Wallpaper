import * as THREE from './lib/three.module.min.js';

const FPS_CLEAR_INTERVAL_MS = 60000; // 1 frame / 60s on clear/mostly-clear skies (~0% GPU)
const FPS_CLOUD_INTERVAL_MS = 250;   // 4 FPS for slow calm cloud drift
const FPS_STORM_INTERVAL_MS = 66;    // 15 FPS for active rain / thunderstorm
const TELEMETRY_INTERVAL_MS = 250;
const CAMERA_FOV_DEG = 38;
const CAMERA_Z = 12;

const SKY_STOPS = [
    { alt: -18, top: [5, 10, 26],    mid: [9, 18, 42],    hor: [15, 28, 58],   bright: 0.05 },
    { alt: -12, top: [8, 14, 36],    mid: [18, 26, 58],   hor: [32, 38, 74],   bright: 0.10 },
    { alt: -7,  top: [18, 28, 66],   mid: [48, 46, 86],   hor: [118, 76, 84],  bright: 0.22 },
    { alt: -2,  top: [34, 56, 110],  mid: [108, 82, 114], hor: [212, 116, 78], bright: 0.38 },
    { alt: 0,   top: [46, 80, 142],  mid: [148, 112, 128],hor: [246, 146, 82], bright: 0.50 },
    { alt: 5,   top: [48, 104, 174], mid: [122, 160, 204],hor: [250, 198, 138],bright: 0.66 },
    { alt: 16,  top: [28, 98, 186],  mid: [82, 154, 224], hor: [188, 222, 248],bright: 0.84 },
    { alt: 45,  top: [16, 84, 176],  mid: [62, 142, 220], hor: [162, 212, 248],bright: 0.96 }
];

const clamp = (v, lo, hi) => Math.max(lo, Math.min(hi, v));
const lerp = (a, b, t) => a + (b - a) * t;
const smoothstep = (e0, e1, x) => {
    if (e0 > e1) {
        const t = clamp((x - e1) / Math.max(1e-6, e0 - e1), 0, 1);
        return 1 - t * t * (3 - 2 * t);
    }
    const t = clamp((x - e0) / Math.max(1e-6, e1 - e0), 0, 1);
    return t * t * (3 - 2 * t);
};

function lerpRgb(c1, c2, t) {
    return [lerp(c1[0], c2[0], t), lerp(c1[1], c2[1], t), lerp(c1[2], c2[2], t)];
}

function rgbToLinearVec(rgb, targetVec) {
    targetVec.set(
        THREE.MathUtils.clamp(rgb[0] / 255, 0, 1),
        THREE.MathUtils.clamp(rgb[1] / 255, 0, 1),
        THREE.MathUtils.clamp(rgb[2] / 255, 0, 1)
    );
    return targetVec;
}

function createRng(seed) {
    let s = seed >>> 0;
    return () => {
        s = (s * 1664525 + 1013904223) >>> 0;
        return s / 4294967296;
    };
}

// Icon-safe open sky zone: X ∈ [34%, 66%], Y ∈ [16%, 52%]
function projectCelestialToScreenPct(azDeg, altDeg) {
    const azNorm = clamp((azDeg - 70) / 220, 0, 1);
    const xPct = 34 + azNorm * 32;
    const altClamped = clamp(altDeg, 0, 75);
    const yNorm = Math.sin((altClamped * Math.PI) / 180) / Math.sin((75 * Math.PI) / 180);
    const yPct = 52 - yNorm * 36;
    return { xPct, yPct };
}

function computeSkyPalette(sunAltDeg, effectiveCloud, weatherCode, visibility, windSpeed) {
    const clampedAlt = clamp(sunAltDeg, -18, 45);
    let lo = SKY_STOPS[0];
    let hi = SKY_STOPS[SKY_STOPS.length - 1];
    for (let i = 0; i < SKY_STOPS.length - 1; i++) {
        if (clampedAlt >= SKY_STOPS[i].alt && clampedAlt <= SKY_STOPS[i + 1].alt) {
            lo = SKY_STOPS[i];
            hi = SKY_STOPS[i + 1];
            break;
        }
    }
    const t = clamp((clampedAlt - lo.alt) / Math.max(0.001, hi.alt - lo.alt), 0, 1);
    let top = lerpRgb(lo.top, hi.top, t);
    let mid = lerpRgb(lo.mid, hi.mid, t);
    let hor = lerpRgb(lo.hor, hi.hor, t);
    let bright = lerp(lo.bright, hi.bright, t);

    const isStorm = weatherCode >= 95 && weatherCode < 999;
    const isRain = (weatherCode >= 51 && weatherCode <= 67) || (weatherCode >= 80 && weatherCode <= 82);
    const isFog = weatherCode === 45 || weatherCode === 48 || visibility < 3500;
    const isDust = weatherCode === 999 || (!isRain && !isStorm && !isFog && windSpeed > 28);

    const overcast = clamp(
        (effectiveCloud >= 15 ? (effectiveCloud - 10) / 90 : 0) * 0.56 +
        (isRain ? 0.25 : 0) +
        (isStorm ? 0.36 : 0) +
        (isFog ? 0.24 : 0),
        0,
        1
    );

    if (overcast > 0.01) {
        const isNightPal = bright < 0.14;
        if (isNightPal) {
            // Keep deep dark navy sky (#040814) in cloud rifts instead of washing to flat charcoal gray
            top = lerpRgb(top, [4, 8, 20], overcast * 0.65);
            mid = lerpRgb(mid, [6, 12, 26], overcast * 0.55);
            hor = lerpRgb(hor, [11, 18, 34], overcast * 0.45);
            bright *= lerp(1, 0.88, overcast);
        } else {
            const ns = Math.max(0.14, bright);
            const tTop = isStorm ? [18, 24, 36] : [Math.min(255, 128 * ns + 38), Math.min(255, 152 * ns + 42), Math.min(255, 182 * ns + 44)];
            const tMid = isStorm ? [26, 34, 48] : [Math.min(255, 154 * ns + 42), Math.min(255, 172 * ns + 44), Math.min(255, 194 * ns + 44)];
            const tHor = isStorm ? [36, 46, 62] : [Math.min(255, 178 * ns + 44), Math.min(255, 190 * ns + 44), Math.min(255, 206 * ns + 42)];
            const blendScale = isStorm ? 0.88 : lerp(0.58, 0.78, smoothstep(0.45, 0.85, overcast));
            top = lerpRgb(top, tTop, overcast * blendScale);
            mid = lerpRgb(mid, tMid, overcast * (blendScale * 0.94));
            hor = lerpRgb(hor, tHor, overcast * (blendScale * 0.88));
            bright *= lerp(1, isStorm ? 0.62 : 0.88, overcast);
        }
    }

    if (isDust) {
        const dustCol = bright > 0.35 ? [198, 160, 114] : [76, 58, 42];
        top = lerpRgb(top, dustCol, 0.24);
        mid = lerpRgb(mid, dustCol, 0.38);
        hor = lerpRgb(hor, dustCol, 0.54);
    }

    return { top, mid, hor, bright, isStorm, isRain, isFog, isDust, overcast };
}

// =========================================================================
// GLSL SHADERS
// =========================================================================

const FULLSCREEN_VERT = /* glsl */`
varying vec2 vUv;
void main() {
    vUv = uv;
    gl_Position = vec4(position.xy, 0.0, 1.0);
}
`;

const SKY_DOME_FRAG = /* glsl */`
precision highp float;

varying vec2 vUv;

uniform vec3 uSkyTop;
uniform vec3 uSkyMid;
uniform vec3 uSkyHoriz;
uniform vec2 uSunUv;
uniform vec2 uMoonUv;
uniform vec2 uResolution;
uniform float uSunAlt;
uniform float uSunVisible;
uniform float uMoonVisible;
uniform float uMoonIllum;
uniform float uCloudCover;
uniform float uNightFactor;
uniform float uVisibilityFog;
uniform float uDustFactor;
uniform float uLightning;
uniform float uBright;

float hash12(vec2 p) {
    vec3 p3 = fract(vec3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return fract((p3.x + p3.y) * p3.z);
}

void main() {
    float aspect = uResolution.x / max(1.0, uResolution.y);
    float y = clamp(vUv.y, 0.0, 1.0);

    // Rich Rayleigh-inspired vertical gradient with deep sapphire zenith depth
    float midBand = smoothstep(0.0, 0.46, y);
    float topBand = smoothstep(0.24, 1.0, y);
    vec3 col = mix(uSkyHoriz, uSkyMid, pow(max(midBand, 0.0), 0.72));
    col = mix(col, uSkyTop, pow(max(topBand, 0.0), 0.88));

    // Aspect-corrected vector from Sun
    vec2 sunDelta = vUv - uSunUv;
    sunDelta.x *= aspect;
    float sunDist = length(sunDelta);

    // Mie forward scattering solar aureole & twilight horizon glow
    float lowSun = 1.0 - smoothstep(-2.0, 20.0, uSunAlt);
    float cloudAtten = 1.0 - clamp(uCloudCover / 120.0, 0.0, 0.62);
    float sunPresence = smoothstep(-14.0, -1.0, uSunAlt);

    vec3 mieWarm = vec3(1.0, 0.58, 0.24);
    vec3 mieDay = vec3(1.0, 0.94, 0.82);
    vec3 mieColor = mix(mieDay, mieWarm, lowSun);

    float wideMie = exp(-sunDist * 2.0) * (0.20 + 0.34 * lowSun) * sunPresence * cloudAtten;
    float tightMie = exp(-sunDist * 6.8) * (0.22 + 0.22 * lowSun) * uSunVisible * cloudAtten;
    col += mieColor * (wideMie + tightMie * 0.68);

    // Horizon twilight belt around solar azimuth during dawn/dusk
    float horizBelt = exp(-pow(max(y * 3.0, 0.0), 1.40)) * smoothstep(-13.0, -2.0, uSunAlt) * (1.0 - smoothstep(4.0, 18.0, uSunAlt));
    float azFocus = exp(-abs(vUv.x - uSunUv.x) * 1.35);
    col += vec3(0.95, 0.44, 0.20) * horizBelt * (0.14 + 0.24 * azFocus) * cloudAtten;

    // Wide cinematic moonlight atmospheric scatter glow fading smoothly into deep zenith sky
    if (uMoonVisible > 0.01 && uNightFactor > 0.05) {
        vec2 moonDelta = vUv - uMoonUv;
        moonDelta.x *= aspect;
        float moonDist = length(moonDelta);
        float cloudBoost = 1.0 + 0.45 * clamp(uCloudCover / 100.0, 0.0, 1.0);

        float canopyGlow = exp(-moonDist * 1.45) * (0.14 + 0.16 * uMoonIllum) * uMoonVisible * uNightFactor;
        float mieMoon = exp(-moonDist * 4.2) * uMoonIllum * uMoonVisible * uNightFactor * 0.22 * cloudBoost;
        col += vec3(0.32, 0.45, 0.70) * canopyGlow * 0.72;
        col += vec3(0.62, 0.76, 0.96) * mieMoon;
    }

    // Natural horizon airglow / aerial-perspective depth gradient (bottom 25% of sky)
    float airglowBand = smoothstep(0.28, 0.0, y);
    float airglowCurve = pow(max(airglowBand, 0.0), 1.65);
    vec3 nightAirglow = vec3(0.08, 0.13, 0.22) * (0.65 + 0.45 * clamp(uCloudCover / 100.0, 0.0, 1.0));
    col += nightAirglow * airglowCurve * uNightFactor;

    // Subtle aerial-perspective depth lift during daytime & golden hour
    vec3 dayLift = mix(vec3(0.08, 0.13, 0.20), vec3(0.18, 0.11, 0.06), lowSun);
    float dayBand = smoothstep(0.24, 0.0, y);
    col += dayLift * pow(max(dayBand, 0.0), 2.0) * (1.0 - uNightFactor) * 0.24;

    // Low-altitude mist/fog & warm dust veil
    float lowVeil = 1.0 - smoothstep(0.0, 0.68, y);
    vec3 fogCol = mix(vec3(0.16, 0.21, 0.30), vec3(0.76, 0.80, 0.85), clamp(uBright, 0.0, 1.0));
    col = mix(col, fogCol, uVisibilityFog * lowVeil * 0.58);

    vec3 dustCol = mix(vec3(0.32, 0.24, 0.18), vec3(0.80, 0.65, 0.46), clamp(uBright, 0.0, 1.0));
    col = mix(col, dustCol, uDustFactor * (0.28 + 0.42 * lowVeil));

    // Thunderstorm subtle sky flash
    col += vec3(0.72, 0.82, 1.0) * uLightning * 0.32 * (0.35 + 0.65 * smoothstep(0.1, 0.9, y));

    // Interleaved dithering eliminates 8-bit banding on smooth 4K sky gradients
    float dither = (hash12(gl_FragCoord.xy) - 0.5) / 255.0;
    col = clamp(col + dither, 0.0, 1.0);

    gl_FragColor = vec4(col, 1.0);
}
`;

const STARS_VERT = /* glsl */`
attribute float aHero;
attribute float aMag;
attribute float aSize;
attribute vec3 aColor;
attribute float aPhase;
attribute float aSpeed;

uniform float uTime;
uniform float uPixelRatio;
uniform float uNightVisibility;
uniform float uCloudMask;
uniform float uMoonIllum;
uniform float uGlobalMoonContrast;
uniform vec2 uMoonUv;
uniform float uMoonExcludeActive;
uniform vec2 uResolution;

varying vec3 vColor;
varying float vAlpha;
varying float vHero;
varying float vCoreRadius;

void main() {
    vec2 uv = position.xy * 0.5 + 0.5;
    float aspect = uResolution.x / max(1.0, uResolution.y);

    // Visible across upper 70% of sky, fading smoothly into the horizon airglow band
    float horizonMask = smoothstep(0.28, 0.54, uv.y);

    // Spatial radial moonlight falloff: stars dim near the Moon's glare, crisp across dark rest of sky
    vec2 md = uv - uMoonUv;
    md.x *= aspect;
    float moonDist = length(md);
    float glareRadius = mix(0.14, 0.36, clamp(uMoonIllum, 0.0, 1.0));
    float moonRadialMask = uMoonExcludeActive > 0.5
        ? smoothstep(0.08, glareRadius, moonDist)
        : 1.0;

    // Slow organic dual-sine atmospheric scintillation
    float twinkle = 0.78 + 0.14 * sin(uTime * aSpeed + aPhase) + 0.08 * sin(uTime * aSpeed * 1.9 + aPhase * 2.3);
    vAlpha = aMag * horizonMask * moonRadialMask * uNightVisibility * uCloudMask * uGlobalMoonContrast * twinkle;
    vColor = aColor;
    vHero = aHero;

    // Render into a padded point sprite so sub-pixel 0.6-1.1px stars stay smooth & alias-free at 4K
    float spritePx = aHero > 0.5 ? max(7.0, aSize * 4.2) : max(3.6, aSize * 3.0);
    gl_PointSize = spritePx * uPixelRatio;
    vCoreRadius = clamp(aSize / spritePx, 0.12, 0.45);

    gl_Position = vec4(position.xy, 0.0, 1.0);
}
`;

const STARS_FRAG = /* glsl */`
precision highp float;
varying vec3 vColor;
varying float vAlpha;
varying float vHero;
varying float vCoreRadius;

void main() {
    if (vAlpha < 0.008) discard;
    vec2 p = gl_PointCoord - 0.5;
    float r = length(p);
    if (r > 0.5) discard;

    // Crisp Gaussian stellar core
    float normR = r / max(0.04, vCoreRadius);
    float core = exp(-normR * normR * 2.3);

    // Subtle soft atmospheric halo + delicate 4-point diffraction glint on hero stars only
    float halo = exp(-r * 7.5) * (vHero > 0.5 ? 0.36 : 0.14);
    float glint = 0.0;
    if (vHero > 0.5) {
        float crossX = exp(-abs(p.y) * 24.0) * exp(-abs(p.x) * 4.2);
        float crossY = exp(-abs(p.x) * 24.0) * exp(-abs(p.y) * 4.2);
        glint = (crossX + crossY) * 0.24;
    }

    float intensity = clamp(core + halo + glint, 0.0, 1.25);
    float edgeFade = 1.0 - smoothstep(0.38, 0.50, r);
    gl_FragColor = vec4(vColor * intensity, intensity * vAlpha * edgeFade);
}
`;

const MOON_HALO_VERT = /* glsl */`
varying vec2 vUv;
void main() {
    vUv = uv;
    gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0);
}
`;

const MOON_HALO_FRAG = /* glsl */`
precision highp float;
varying vec2 vUv;

uniform float uOpacity;
uniform float uIllum;
uniform float uCloudScatter;
uniform float uDiscUvRadius;

void main() {
    vec2 p = vUv - 0.5;
    float dist = length(p) * 2.0; // 0 center .. 1 edge
    if (dist >= 1.0) discard;

    // Strictly monotonic exponential falloff — ZERO ring peak and ZERO hard outer circle edge
    float cloudMist = smoothstep(0.50, 1.0, uCloudScatter);
    float falloffRate = mix(4.2, 2.8, cloudMist);
    float glow = exp(-dist * falloffRate) * smoothstep(1.0, 0.25, dist);
    float maxAlpha = mix(0.18, 0.26, cloudMist);

    vec3 haloCol = mix(vec3(0.68, 0.80, 0.96), vec3(0.84, 0.91, 1.0), exp(-dist * 2.2));
    float intensity = glow * maxAlpha * uOpacity * (0.25 + 0.75 * uIllum);

    gl_FragColor = vec4(haloCol * intensity, intensity);
}
`;

const SUN_SURFACE_VERT = /* glsl */`
varying vec3 vNormalObj;
varying vec3 vNormalView;
varying vec3 vViewPos;

void main() {
    vNormalObj = normalize(position);
    vec4 mvPos = modelViewMatrix * vec4(position, 1.0);
    vViewPos = -mvPos.xyz;
    vNormalView = normalize(normalMatrix * normal);
    gl_Position = projectionMatrix * mvPos;
}
`;

const SUN_SURFACE_FRAG = /* glsl */`
precision highp float;

varying vec3 vNormalObj;
varying vec3 vNormalView;
varying vec3 vViewPos;

uniform float uTime;
uniform float uWarmth;     // 1.0 near horizon amber-gold, 0.0 midday white-gold
uniform float uCloudCover; // 0..100
uniform float uOpacity;

float hash31(vec3 p) {
    p = fract(p * 0.1031);
    p += dot(p, p.yzx + 33.33);
    return fract((p.x + p.y) * p.z);
}

float vnoise3(vec3 p) {
    vec3 i = floor(p);
    vec3 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);

    float n000 = hash31(i + vec3(0.0, 0.0, 0.0));
    float n100 = hash31(i + vec3(1.0, 0.0, 0.0));
    float n010 = hash31(i + vec3(0.0, 1.0, 0.0));
    float n110 = hash31(i + vec3(1.0, 1.0, 0.0));
    float n001 = hash31(i + vec3(0.0, 0.0, 1.0));
    float n101 = hash31(i + vec3(1.0, 0.0, 1.0));
    float n011 = hash31(i + vec3(0.0, 1.0, 1.0));
    float n111 = hash31(i + vec3(1.0, 1.0, 1.0));

    float nx00 = mix(n000, n100, f.x);
    float nx10 = mix(n010, n110, f.x);
    float nx01 = mix(n001, n101, f.x);
    float nx11 = mix(n011, n111, f.x);

    float nxy0 = mix(nx00, nx10, f.y);
    float nxy1 = mix(nx01, nx11, f.y);
    return mix(nxy0, nxy1, f.z);
}

float fbm3(vec3 p) {
    float v = 0.0;
    float amp = 0.5;
    for (int i = 0; i < 4; i++) {
        v += amp * vnoise3(p);
        p *= 2.08;
        amp *= 0.5;
    }
    return v;
}

void main() {
    vec3 n = normalize(vNormalView);
    vec3 v = normalize(vViewPos);
    float ndotv = clamp(dot(n, v), 0.0, 1.0);

    // Subtle animated solar granulation plasma
    vec3 sp = vNormalObj * 4.2 + vec3(uTime * 0.07, -uTime * 0.045, uTime * 0.03);
    float gran = fbm3(sp);
    float fine = fbm3(sp * 2.2 - vec3(0.0, uTime * 0.06, uTime * 0.04));
    float plasma = gran * 0.65 + fine * 0.35;

    // Physical limb darkening
    float limb = pow(max(ndotv, 0.0), 0.48);
    float edgeSoft = smoothstep(0.0, 0.26, ndotv);

    vec3 dayCore = vec3(1.0, 0.98, 0.90);
    vec3 dayEdge = vec3(1.0, 0.78, 0.40);
    vec3 lowCore = vec3(1.0, 0.84, 0.52);
    vec3 lowEdge = vec3(0.96, 0.38, 0.14);

    vec3 coreCol = mix(dayCore, lowCore, uWarmth);
    vec3 edgeCol = mix(dayEdge, lowEdge, uWarmth);

    vec3 col = mix(edgeCol, coreCol, limb * (0.82 + 0.30 * plasma));
    // Soften direct disk through clouds
    float cloudSoft = 1.0 - clamp(uCloudCover / 135.0, 0.0, 0.60);
    col = mix(col, vec3(0.96, 0.93, 0.88), clamp((uCloudCover - 25.0) / 110.0, 0.0, 0.48));

    float alpha = edgeSoft * uOpacity * cloudSoft;
    gl_FragColor = vec4(col, alpha);
}
`;

const SUN_CORONA_FRAG = /* glsl */`
precision highp float;
varying vec2 vUv;

uniform float uTime;
uniform float uWarmth;
uniform float uCloudCover;
uniform float uOpacity;

void main() {
    vec2 p = vUv - 0.5;
    float r = length(p) * 2.0;
    if (r > 1.0) discard;

    float angle = atan(p.y, p.x);
    float edgeMask = 1.0 - smoothstep(0.72, 1.0, r);

    // Subtle cinematic rotating god-rays
    float rayA = sin(angle * 7.0 + uTime * 0.09) * 0.5 + 0.5;
    float rayB = sin(angle * 13.0 - uTime * 0.06) * 0.5 + 0.5;
    float rays = pow(max(rayA * 0.55 + rayB * 0.45, 0.0), 2.6);

    float cloudSpread = clamp(uCloudCover / 100.0, 0.0, 1.0);
    float innerCorona = exp(-r * 5.0) * (0.78 - 0.22 * cloudSpread);
    float midBloom = exp(-r * (2.6 - 0.75 * cloudSpread)) * (0.38 + 0.14 * cloudSpread);
    float godRays = exp(-r * 2.35) * rays * 0.14 * (1.0 - 0.72 * cloudSpread);

    vec3 dayGlow = vec3(1.0, 0.92, 0.72);
    vec3 warmGlow = vec3(1.0, 0.56, 0.20);
    vec3 glowCol = mix(dayGlow, warmGlow, uWarmth);

    float intensity = (innerCorona + midBloom + godRays) * edgeMask * uOpacity;
    gl_FragColor = vec4(glowCol * intensity, intensity);
}
`;

const VOLUMETRIC_CLOUDS_FRAG = /* glsl */`
precision highp float;
varying vec2 vUv;

uniform sampler2D uCloudTex;
uniform float uTime;
uniform float uWind;
uniform vec2 uResolution;
uniform vec2 uLightUv;
uniform float uLightStrength;
uniform vec3 uLightColor;
uniform vec3 uCloudLit;
uniform vec3 uCloudShadow;
uniform float uCoverLow;
uniform float uCoverMid;
uniform float uCoverHigh;
uniform float uCoverTotal;
uniform float uWispyMode;
uniform float uWispyOpacity;
uniform float uVisibilityFog;
uniform float uDustFactor;
uniform float uStormFactor;
uniform float uLightning;
uniform float uBright;
uniform float uNightFactor;
uniform float uMoonIllum;

float sampleDeckDensity(vec2 p, vec2 macroOffset, float billowWeight, float erodeAmt) {
    vec4 tex = texture2D(uCloudTex, p);
    float macro = texture2D(uCloudTex, p * 0.37 + macroOffset).a;
    float fine = texture2D(uCloudTex, p * 2.45 + macroOffset * 1.7).b;
    float base = mix(tex.r, tex.g, billowWeight);
    // Modulate gently with macro rift map so clouds group naturally with zero visible tiling
    float grouped = mix(base, base * (0.72 + 0.50 * macro), 0.50);
    // Erode wispy cumulus edges sharply using two scales of fine fBM detail
    float detail = tex.b * 0.58 + fine * 0.42;
    float eroded = grouped - (1.0 - detail) * erodeAmt;
    return clamp(eroded, 0.0, 1.0);
}

void main() {
    float aspect = uResolution.x / max(1.0, uResolution.y);
    float y = clamp(vUv.y, 0.0, 1.0);

    // Perspective sky dome mapping with smooth horizon fade
    float skyY = y + 0.40;
    vec2 skyP = vec2((vUv.x - 0.5) * aspect / skyY, 1.0 / skyY);
    float windDrift = uTime * (0.010 + clamp(uWind, 2.0, 45.0) * 0.00080);

    float horizFade = smoothstep(0.01, 0.16, y);
    vec2 toLight = uLightUv - vUv;
    toLight.x *= aspect;
    float lightDist = length(toLight);
    vec2 lightDir = lightDist > 0.001 ? normalize(toLight) : vec2(0.0, 1.0);

    // skyP.y = 1/(y+0.40) decreases as screen vUv.y increases, so invert Y for directional taps
    vec2 skyLightDir = vec2(lightDir.x, -lightDir.y);

    float dayWeight = 1.0 - uNightFactor;
    float dayLift = dayWeight * (1.0 - uStormFactor * 0.78);
    float sunForward = pow(max(1.0 - clamp(lightDist * 1.35, 0.0, 1.0), 0.0), 2.2) * uLightStrength * dayWeight;
    float sunCoreGlow = exp(-lightDist * 2.6) * uLightStrength * dayWeight;
    float sunThinMask = exp(-lightDist * 7.8) * uLightStrength * dayWeight;
    float moonProximity = exp(-lightDist * 1.75) * (0.28 + 0.72 * uMoonIllum) * uNightFactor;
    float litHeightBias = clamp(0.34 + 0.42 * y + 0.24 * sunForward + 0.24 * moonProximity, 0.0, 1.0);

    // Accumulate in premultiplied space, then un-premultiply at the end for exact straight-alpha blending!
    // (Prevents semi-transparent clouds from double-multiplying alpha against black.)
    vec3 pmCol = vec3(0.0);
    float alpha = 0.0;

    if (uWispyMode > 0.5) {
        vec2 pW = skyP * vec2(0.26, 0.26) + vec2(windDrift * 0.018, 0.17);
        vec4 tw = texture2D(uCloudTex, pW);
        float filament = smoothstep(0.54, 0.84, tw.b * 0.72 + tw.r * 0.28);
        float aW = filament * uWispyOpacity * horizFade;
        if (aW > 0.004) {
            vec3 cW = mix(uCloudShadow, uCloudLit, 0.84) + uLightColor * (sunForward * 0.42 + sunCoreGlow * 0.25);
            pmCol = cW * aW;
            alpha = aW;
        }
    } else {
        // Gentle rotations keep natural horizontal cumulus horizons while avoiding deck alignment
        mat2 rotH = mat2(0.995, -0.105, 0.105, 0.995); // ~6 deg
        mat2 rotM = mat2(0.990,  0.139, -0.139, 0.990); // ~-8 deg
        mat2 rotL = mat2(0.993, -0.122, 0.122, 0.993); // ~7 deg

        vec2 pHigh = rotH * (skyP * vec2(0.24, 0.25)) + vec2(windDrift * 0.016, 0.17);
        vec2 pMid  = rotM * (skyP * vec2(0.32, 0.36)) + vec2(windDrift * 0.030, 0.53);
        vec2 pLow  = rotL * (skyP * vec2(0.40, 0.44)) + vec2(windDrift * 0.048, 0.81);

        vec4 tHigh = texture2D(uCloudTex, pHigh);
        float mHigh = texture2D(uCloudTex, pHigh * 0.41 + vec2(0.31, 0.77)).a;
        float fHigh = texture2D(uCloudTex, pHigh * 2.20 + vec2(0.53, 0.21)).b;
        float nHigh = clamp((tHigh.b * 0.48 + tHigh.r * 0.32 + fHigh * 0.20) * (0.76 + 0.44 * mHigh), 0.0, 1.0);

        float nMid = sampleDeckDensity(pMid, vec2(0.19, 0.63), 0.30, 0.16);
        float nLow = sampleDeckDensity(pLow, vec2(0.67, 0.29), 0.38, 0.18);

        // Overcast retains soft silver layered structure while partly cloudy has crisp cumulus & rifts
        float tHighThr = mix(0.64, 0.28, clamp(uCoverHigh, 0.0, 0.95));
        float tMidThr  = mix(0.62, 0.24, clamp(uCoverMid,  0.0, 0.95));
        float tLowThr  = mix(0.60, 0.26, clamp(uCoverLow,  0.0, 0.95));

        float dHigh = uCoverHigh < 0.02 ? 0.0 : smoothstep(tHighThr, tHighThr + 0.24, nHigh);
        float dMid  = uCoverMid  < 0.02 ? 0.0 : smoothstep(tMidThr,  tMidThr  + 0.19, nMid);
        float dLow  = uCoverLow  < 0.02 ? 0.0 : smoothstep(tLowThr,  tLowThr  + 0.17, nLow);

        // Gentle thinning directly over the solar disk so the Sun glows smoothly from inside the sky
        float sunClear = 1.0 - sunThinMask * 0.26 * (1.0 - uStormFactor * 0.65);

        // Correct directional Beer-Lambert relief toward the Sun/Moon
        vec2 slopeSky = skyLightDir * 0.026 + vec2(0.0, -0.015);
        float nMidLit = sampleDeckDensity(pMid + rotM * slopeSky, vec2(0.19, 0.63), 0.30, 0.16);
        float nLowLit = sampleDeckDensity(pLow + rotL * (slopeSky * 1.15), vec2(0.67, 0.29), 0.38, 0.18);

        float baseBiasMid = mix(0.30, 0.62, dayLift) + 0.18 * litHeightBias;
        float baseBiasLow = mix(0.24, 0.56, dayLift) + 0.20 * litHeightBias;
        float billowMid = clamp((nMid - nMidLit) * 3.0 + baseBiasMid, 0.0, 1.0);
        float billowLow = clamp((nLow - nLowLit) * 3.4 + baseBiasLow, 0.0, 1.0);

        // Luminous silver-slate moonlight top/edge scattering (#4A628A -> #8FA9CC near Moon)
        vec3 moonSilverEdge = vec3(0.56, 0.66, 0.80);
        vec3 moonRimBoost = mix(vec3(0.22, 0.32, 0.48), moonSilverEdge, clamp(moonProximity * 1.55, 0.0, 1.0));
        float nightRimWeight = uNightFactor * (0.35 + 0.65 * uMoonIllum);

        // Composite High -> Mid -> Low (Porter-Duff OVER in premultiplied space)
        if (dHigh > 0.01) {
            float aH = clamp(dHigh * (0.36 + 0.12 * uNightFactor) * horizFade * sunClear, 0.0, 0.68);
            float hTone = mix(0.38, 0.74, dayLift) + 0.34 * smoothstep(tHighThr, 0.82, nHigh);
            vec3 cH = mix(uCloudShadow, uCloudLit, clamp(hTone, 0.0, 1.0));
            cH += moonRimBoost * moonProximity * 0.40 * nightRimWeight;
            cH += uLightColor * (sunForward * 0.22 + sunCoreGlow * 0.16) * (1.0 - uStormFactor * 0.7);
            pmCol = cH * aH + pmCol * (1.0 - aH);
            alpha = aH + alpha * (1.0 - aH);
        }

        if (dMid > 0.01) {
            float thinMid = smoothstep(0.05, 0.52, dMid) * (1.0 - smoothstep(0.62, 1.0, dMid));
            float aM = clamp(dMid * (0.68 + 0.16 * uStormFactor) * horizFade * sunClear, 0.0, 0.90);
            vec3 cM = mix(uCloudShadow, uCloudLit, billowMid);
            cM += moonRimBoost * pow(billowMid, 1.6) * (0.28 + 0.78 * moonProximity) * nightRimWeight;
            cM += uLightColor * (sunForward * (0.16 + 0.14 * thinMid) + sunCoreGlow * (0.16 + 0.12 * thinMid)) * (1.0 - uStormFactor * 0.7);
            pmCol = cM * aM + pmCol * (1.0 - aM);
            alpha = aM + alpha * (1.0 - aM);
        }

        if (dLow > 0.01) {
            float thinLow = smoothstep(0.05, 0.52, dLow) * (1.0 - smoothstep(0.62, 1.0, dLow));
            float aL = clamp(dLow * (0.78 + 0.14 * uStormFactor) * horizFade * sunClear, 0.0, 0.93);
            vec3 underShade = uCloudShadow * (1.0 - 0.24 * uStormFactor);
            vec3 cL = mix(underShade, uCloudLit, billowLow);
            cL += moonRimBoost * pow(billowLow, 1.5) * (0.34 + 0.85 * moonProximity) * nightRimWeight;
            cL += uLightColor * (sunForward * (0.18 + 0.18 * thinLow) + sunCoreGlow * (0.18 + 0.14 * thinLow)) * (1.0 - uStormFactor * 0.7);
            cL += vec3(0.78, 0.88, 1.0) * uLightning * (0.55 + 0.45 * dLow);
            pmCol = cL * aL + pmCol * (1.0 - aL);
            alpha = aL + alpha * (1.0 - aL);
        }
    }

    // Subtle visibility fog banks hugging lower half of screen (texture-sampled)
    if (uVisibilityFog > 0.01) {
        float fogBand = 1.0 - smoothstep(0.0, 0.58, y);
        float fogNoise = texture2D(uCloudTex, vec2(vUv.x * 0.42 + windDrift * 0.03, vUv.y * 0.65)).r;
        float aFog = clamp(uVisibilityFog * fogBand * (0.26 + 0.28 * fogNoise), 0.0, 0.72);
        vec3 cFog = mix(vec3(0.18, 0.22, 0.30), vec3(0.84, 0.88, 0.92), clamp(uBright, 0.0, 1.0));
        pmCol = cFog * aFog + pmCol * (1.0 - aFog);
        alpha = aFog + alpha * (1.0 - aFog);
    }

    // Subtle warm dust wisps when windy/dusty (texture-sampled)
    if (uDustFactor > 0.01) {
        float dustBand = 1.0 - smoothstep(0.0, 0.72, y);
        float dn = texture2D(uCloudTex, vec2(vUv.x * 0.38 - windDrift * 0.08, vUv.y * 0.55)).r;
        float aDust = clamp(uDustFactor * dustBand * (0.14 + 0.22 * dn), 0.0, 0.65);
        vec3 cDust = mix(vec3(0.36, 0.28, 0.20), vec3(0.84, 0.68, 0.46), clamp(uBright, 0.0, 1.0));
        pmCol = cDust * aDust + pmCol * (1.0 - aDust);
        alpha = aDust + alpha * (1.0 - aDust);
    }

    if (alpha < 0.005) discard;
    vec3 straightCol = pmCol / max(alpha, 0.001);
    gl_FragColor = vec4(clamp(straightCol, 0.0, 1.0), clamp(alpha, 0.0, 0.92));
}
`;

// Lightweight foreground cloud veil positioned strictly in front of Sun/Moon
const FOREGROUND_CLOUD_VEIL_FRAG = /* glsl */`
precision highp float;
varying vec2 vUv;

uniform sampler2D uCloudTex;
uniform float uTime;
uniform float uWind;
uniform vec2 uResolution;
uniform vec2 uTargetUv;
uniform float uTargetStrength;
uniform float uNightFactor;
uniform float uCloudFactor;
uniform vec3 uCloudLit;
uniform vec3 uCloudShadow;
uniform vec3 uLightColor;

void main() {
    float aspect = uResolution.x / max(1.0, uResolution.y);
    float y = clamp(vUv.y, 0.0, 1.0);

    // Fade all four viewport edges cleanly to 0.0 so no plane boundary can ever clip a cloud
    float edgeFade = smoothstep(0.0, 0.08, vUv.x)
                   * smoothstep(1.0, 0.92, vUv.x)
                   * smoothstep(0.04, 0.24, y)
                   * smoothstep(1.0, 0.90, y);
    if (edgeFade < 0.004) discard;

    vec2 toTarget = vUv - uTargetUv;
    toTarget.x *= aspect;
    float targetDist = length(toTarget);

    float drift = uTime * (0.010 + clamp(uWind, 2.0, 45.0) * 0.00085);
    vec4 t1 = texture2D(uCloudTex, vec2(toTarget.x * 0.65 + drift * 0.055, toTarget.y * 1.15) + vec2(0.27, 0.41));
    vec4 t2 = texture2D(uCloudTex, vec2(toTarget.x * 1.20 + drift * 0.085, toTarget.y * 1.85) + vec2(0.63, 0.19));
    float wispN = t1.b * 0.60 + t2.r * 0.40;
    float nWarp = (wispN - 0.46) * 0.048;

    float yDiag = toTarget.y - toTarget.x * 0.16;
    float lowerBand = exp(-pow((yDiag + 0.014 + nWarp) * 10.5, 2.0)) * exp(-pow(toTarget.x * 1.55, 2.0));
    float upperWisp = exp(-pow((yDiag - 0.046 - nWarp * 0.7) * 18.0, 2.0)) * exp(-pow((toTarget.x + 0.025) * 2.1, 2.0));
    float ambientStreaks = smoothstep(mix(0.62, 0.42, uCloudFactor), 0.80, wispN) * exp(-targetDist * 2.4) * 0.42;
    float overcastVeil = smoothstep(0.55, 1.0, uCloudFactor) * exp(-targetDist * 4.5) * 0.16;

    float veilShape = clamp(lowerBand * (0.62 + 0.60 * smoothstep(0.22, 0.72, wispN)) + upperWisp * 0.50 + ambientStreaks, 0.0, 1.0);

    // Daytime: strictly soft, translucent sunlit misty veil (max alpha 0.26-0.36)
    // Nighttime: crisp diagonal silver-white backlit wisps across the 3D Moon disk (max alpha 0.22-0.56)
    float dayMaxAlpha = mix(0.18, 0.34, smoothstep(0.25, 0.90, uCloudFactor));
    float nightMaxAlpha = mix(0.22, 0.56, smoothstep(0.25, 0.90, uCloudFactor));
    float targetAlpha = mix(dayMaxAlpha, nightMaxAlpha, uNightFactor);

    float alpha = clamp(veilShape * targetAlpha + overcastVeil * mix(0.45, 1.0, uNightFactor), 0.0, mix(0.36, 0.56, uNightFactor)) * edgeFade;
    if (alpha < 0.005) discard;

    float forwardScatter = exp(-targetDist * 4.0) * (0.45 + 0.55 * uTargetStrength);
    vec3 dayVeil = mix(uCloudLit, mix(vec3(1.0, 0.99, 0.96), uLightColor, 0.45), clamp(forwardScatter, 0.0, 0.90));
    vec3 nightCore = mix(uCloudShadow, uCloudLit, 0.76);
    vec3 nightVeil = mix(nightCore, vec3(0.90, 0.95, 1.0), clamp(forwardScatter * (0.40 + 0.60 * uTargetStrength), 0.0, 0.96));
    vec3 veilCol = mix(dayVeil, nightVeil, uNightFactor);

    gl_FragColor = vec4(clamp(veilCol, 0.0, 1.0), alpha);
}
`;

const RAIN_VERT = /* glsl */`
attribute float aSeed;
attribute float aTail;
attribute float aSpeed;

uniform float uTime;
uniform float uSlant;
uniform float uLength;
uniform float uIntensity;

varying float vAlpha;

void main() {
    float xBase = fract(aSeed * 17.31);
    float yStart = fract(aSeed * 91.73 - uTime * aSpeed);
    float x = fract(xBase + (1.0 - yStart) * uSlant);
    float y = yStart;

    // Offset tail end
    x += aTail * uSlant * uLength;
    y += aTail * uLength;

    vAlpha = (1.0 - aTail) * uIntensity * smoothstep(0.0, 0.08, y) * smoothstep(1.0, 0.90, y);
    gl_Position = vec4(x * 2.0 - 1.0, y * 2.0 - 1.0, 0.0, 1.0);
}
`;

const RAIN_FRAG = /* glsl */`
precision highp float;
uniform vec3 uColor;
varying float vAlpha;
void main() {
    if (vAlpha < 0.01) discard;
    gl_FragColor = vec4(uColor, vAlpha);
}
`;

const DUST_VERT = /* glsl */`
attribute float aSeed;
attribute float aSize;

uniform float uTime;
uniform float uPixelRatio;
uniform float uOpacity;

varying float vAlpha;

void main() {
    float x = fract(aSeed * 23.17 + uTime * (0.045 + fract(aSeed * 7.1) * 0.055));
    float y = fract(aSeed * 67.41 + sin(uTime * 0.4 + aSeed * 19.0) * 0.018);
    vAlpha = uOpacity * (0.45 + 0.55 * sin(uTime * 1.2 + aSeed * 40.0));
    gl_Position = vec4(x * 2.0 - 1.0, y * 2.0 - 1.0, 0.0, 1.0);
    gl_PointSize = max(1.2, aSize * uPixelRatio);
}
`;

const DUST_FRAG = /* glsl */`
precision highp float;
uniform vec3 uColor;
varying float vAlpha;
void main() {
    vec2 p = gl_PointCoord - 0.5;
    float r = length(p) * 2.0;
    if (r > 1.0) discard;
    float a = pow(max(1.0 - r, 0.0), 1.8) * vAlpha;
    gl_FragColor = vec4(uColor, a);
}
`;

// =========================================================================
// ENGINE STATE & RUNTIME
// =========================================================================

let canvas = null;
let renderer = null;
let scene = null;
let camera = null;
let initialized = false;
let renderBackend = 'none'; // 'webgl' | 'canvas2d' | 'none'
let ctx2d = null;
let moonImg2d = null;
let moonImg2dLoaded = false;
let moonOffscreen2d = null;
let stars2d = null;
let clouds2d = null;
let rain2d = null;
let resizeBound = false;

let width = 1920;
let height = 1080;
let halfH = 4.13;
let halfW = 7.34;
let pixelRatio = 1;

let renderTimerId = null;
let lastFrameTs = 0;
let lastTelemetryTs = 0;
let animTime = 0;
let isPaused = false;
let contextLost = false;
let onSceneUpdateCb = null;

let skyMesh = null;
let starsPoints = null;
let sunGroup = null;
let sunMesh = null;
let sunCoronaMesh = null;
let moonGroup = null;
let moonMesh = null;
let moonHaloMesh = null;
let moonSunLight = null;
let moonEarthLight = null;
let moonAmbientLight = null;
let cloudMesh = null;
let foregroundCloudMesh = null;
let cloudNoiseTexture = null;
let rainLines = null;
let dustPoints = null;

let lightningStrength = 0;
let nextLightningAt = 6;
let forceTelemetry = true;
let currentFrameIntervalMs = FPS_CLEAR_INTERVAL_MS;

let state = {
    lat: 30.0444,
    lon: 31.2357,
    cloudCover: 5,
    cloudCoverLow: 0,
    cloudCoverMid: 0,
    cloudCoverHigh: 5,
    visibility: 23000,
    precipitation: 0,
    rain: 0,
    weatherCode: 1,
    windSpeed: 8,
    preview: null
};

const tmpTop = new THREE.Vector3();
const tmpMid = new THREE.Vector3();
const tmpHor = new THREE.Vector3();
const tmpLit = new THREE.Vector3();
const tmpShadow = new THREE.Vector3();
const tmpLightCol = new THREE.Vector3();

function updateFrustumMetrics() {
    width = Math.max(320, window.innerWidth || 1920);
    height = Math.max(200, window.innerHeight || 1080);
    // Cap WebGL backbuffer width strictly to 1280px (native 4K HTML/CSS HUD remains razor-sharp)
    const targetScale = Math.min(window.devicePixelRatio || 1, 1280 / Math.max(width, 1));
    pixelRatio = Math.max(0.5, targetScale);
    const aspect = width / height;

    if (camera) {
        camera.aspect = aspect;
        camera.updateProjectionMatrix();
    }
    if (renderer && renderBackend === 'webgl') {
        renderer.setPixelRatio(pixelRatio);
        renderer.setSize(width, height, false);
    } else if (canvas && renderBackend === 'canvas2d') {
        canvas.width = Math.max(320, Math.round(width * pixelRatio));
        canvas.height = Math.max(200, Math.round(height * pixelRatio));
        canvas.style.width = '100%';
        canvas.style.height = '100%';
    }

    halfH = Math.tan(THREE.MathUtils.degToRad(CAMERA_FOV_DEG * 0.5)) * CAMERA_Z;
    halfW = halfH * aspect;

    // Rescale celestial spheres proportionally to viewport height
    if (moonGroup && moonMesh && moonHaloMesh) {
        const moonScale = halfH / 4.13;
        moonGroup.scale.setScalar(moonScale);
    }
    if (sunGroup && sunMesh && sunCoronaMesh) {
        const sunScale = halfH / 4.13;
        sunGroup.scale.setScalar(sunScale);
    }
    if (skyMesh) {
        skyMesh.material.uniforms.uResolution.value.set(width * pixelRatio, height * pixelRatio);
    }
    if (starsPoints) {
        starsPoints.material.uniforms.uPixelRatio.value = pixelRatio;
        starsPoints.material.uniforms.uResolution.value.set(width * pixelRatio, height * pixelRatio);
    }
    if (cloudMesh) {
        cloudMesh.material.uniforms.uResolution.value.set(width * pixelRatio, height * pixelRatio);
    }
    if (foregroundCloudMesh) {
        foregroundCloudMesh.material.uniforms.uResolution.value.set(width * pixelRatio, height * pixelRatio);
    }
    if (dustPoints) {
        dustPoints.material.uniforms.uPixelRatio.value = pixelRatio;
    }
}

function uvToWorld(uvX, uvY) {
    return {
        x: (uvX * 2 - 1) * halfW,
        y: (uvY * 2 - 1) * halfH
    };
}

// Seamless periodic 512x512 RGBA cloud noise texture baked once at startup (zero per-pixel fBM loops)
function buildCloudNoiseTexture() {
    if (cloudNoiseTexture) return cloudNoiseTexture;
    const size = 512;
    const data = new Uint8Array(size * size * 4);

    // Fast deterministic integer hash in [0, 1)
    const hash2 = (x, y, seed) => {
        let h = Math.imul(x, 374761393) + Math.imul(y, 668265263) + Math.imul(seed, 1442695041);
        h = (h ^ (h >>> 13)) | 0;
        h = Math.imul(h, 1274126177);
        h = (h ^ (h >>> 16)) >>> 0;
        return h / 4294967296;
    };

    const makeValueGrid = (px, py, seed) => {
        const g = new Float32Array(px * py);
        for (let y = 0; y < py; y++) {
            const row = y * px;
            for (let x = 0; x < px; x++) {
                g[row + x] = hash2(x, y, seed);
            }
        }
        return g;
    };

    const makeWorleyGrid = (p, seed) => {
        const gx = new Float32Array(p * p);
        const gy = new Float32Array(p * p);
        for (let y = 0; y < p; y++) {
            const row = y * p;
            for (let x = 0; x < p; x++) {
                gx[row + x] = hash2(x, y, seed);
                gy[row + x] = hash2(x, y, seed + 97);
            }
        }
        return { p, mask: p - 1, gx, gy };
    };

    const sampleValue = (grid, px, py, u, v) => {
        const mx = px - 1;
        const my = py - 1;
        const fx = u * px;
        const fy = v * py;
        const x0 = Math.floor(fx);
        const y0 = Math.floor(fy);
        const tx = fx - x0;
        const ty = fy - y0;
        const sx = tx * tx * (3 - 2 * tx);
        const sy = ty * ty * (3 - 2 * ty);

        const ix0 = x0 & mx;
        const ix1 = (x0 + 1) & mx;
        const iy0 = (y0 & my) * px;
        const iy1 = ((y0 + 1) & my) * px;

        const a = grid[iy0 + ix0];
        const b = grid[iy0 + ix1];
        const c = grid[iy1 + ix0];
        const d = grid[iy1 + ix1];
        return (a + (b - a) * sx) + ((c + (d - c) * sx) - (a + (b - a) * sx)) * sy;
    };

    const sampleWorley = (wGrid, u, v) => {
        const p = wGrid.p;
        const mask = wGrid.mask;
        const fx = u * p;
        const fy = v * p;
        const cx = Math.floor(fx);
        const cy = Math.floor(fy);
        let minD2 = 16.0;
        for (let dy = -1; dy <= 1; dy++) {
            const ny = cy + dy;
            const row = (ny & mask) * p;
            for (let dx = -1; dx <= 1; dx++) {
                const nx = cx + dx;
                const idx = row + (nx & mask);
                const ox = nx + wGrid.gx[idx] - fx;
                const oy = ny + wGrid.gy[idx] - fy;
                const d2 = ox * ox + oy * oy;
                if (d2 < minD2) minD2 = d2;
            }
        }
        return clamp(1.0 - Math.sqrt(minD2), 0.0, 1.0);
    };

    // Precompute power-of-2 periodic grids once
    const gV2  = makeValueGrid(2,   2,   11);
    const gV4  = makeValueGrid(4,   4,   23);
    const gV8  = makeValueGrid(8,   8,   37);
    const gV16 = makeValueGrid(16,  16,  53);
    const gV32 = makeValueGrid(32,  32,  71);
    const gV64 = makeValueGrid(64,  64,  89);

    // Horizontally elongated cirrus / wispy edge erosion grids (py = 2 * px)
    const gH16 = makeValueGrid(16,  32,  131);
    const gH32 = makeValueGrid(32,  64,  157);
    const gH64 = makeValueGrid(64,  128, 179);
    const gH128 = makeValueGrid(128, 256, 211);

    const w4  = makeWorleyGrid(4,  307);
    const w8  = makeWorleyGrid(8,  419);
    const w16 = makeWorleyGrid(16, 521);
    const w32 = makeWorleyGrid(32, 617);

    // Precompute normalized coordinate table
    const invSize = 1.0 / size;
    for (let y = 0; y < size; y++) {
        const v = y * invSize;
        const rowOff = y * size * 4;
        for (let x = 0; x < size; x++) {
            const u = x * invSize;

            const n2  = sampleValue(gV2,  2,  2,  u, v);
            const n4  = sampleValue(gV4,  4,  4,  u, v);
            const n8  = sampleValue(gV8,  8,  8,  u, v);
            const n16 = sampleValue(gV16, 16, 16, u, v);
            const n32 = sampleValue(gV32, 32, 32, u, v);
            const n64 = sampleValue(gV64, 64, 64, u, v);

            const cw4  = sampleWorley(w4,  u, v);
            const cw8  = sampleWorley(w8,  u, v);
            const cw16 = sampleWorley(w16, u, v);
            const cw32 = sampleWorley(w32, u, v);

            // R: Base Cumulus Mass (5-octave periodic fBM + inverted Worley cellular billows)
            const fbmR = n4 * 0.40 + n8 * 0.25 + n16 * 0.16 + n32 * 0.11 + n64 * 0.08;
            const worleyR = cw4 * 0.62 + cw8 * 0.38;
            const mass = smoothstep(0.20, 0.84, 0.66 * fbmR + 0.34 * worleyR);

            // G: Billow / Cauliflower Relief (multi-octave Worley + ridged fBM)
            const billowW = cw8 * 0.50 + cw16 * 0.32 + cw32 * 0.18;
            const r16 = 1.0 - Math.abs(n16 * 2.0 - 1.0);
            const r32 = 1.0 - Math.abs(n32 * 2.0 - 1.0);
            const r64 = 1.0 - Math.abs(n64 * 2.0 - 1.0);
            const ridged = r16 * 0.50 + r32 * 0.32 + r64 * 0.18;
            const billow = smoothstep(0.14, 0.90, 0.62 * billowW + 0.38 * ridged);

            // B: Fine Wispy Cirrus & Edge Erosion (stretched horizontally)
            const h16  = sampleValue(gH16,  16,  32,  u, v);
            const h32  = sampleValue(gH32,  32,  64,  u, v);
            const h64  = sampleValue(gH64,  64,  128, u, v);
            const h128 = sampleValue(gH128, 128, 256, u, v);
            const wispy = smoothstep(0.22, 0.82, h16 * 0.44 + h32 * 0.28 + h64 * 0.18 + h128 * 0.10);

            // A: Macro Rift Modulator (breaks up any tiling across the full sky dome)
            const macroRaw = n2 * 0.52 + n4 * 0.31 + n8 * 0.17;
            const macro = lerp(0.18, 1.0, smoothstep(0.24, 0.78, macroRaw));

            const idx = rowOff + x * 4;
            data[idx]     = Math.round(clamp(mass,   0, 1) * 255);
            data[idx + 1] = Math.round(clamp(billow, 0, 1) * 255);
            data[idx + 2] = Math.round(clamp(wispy,  0, 1) * 255);
            data[idx + 3] = Math.round(clamp(macro,  0, 1) * 255);
        }
    }

    cloudNoiseTexture = new THREE.DataTexture(data, size, size, THREE.RGBAFormat, THREE.UnsignedByteType);
    cloudNoiseTexture.wrapS = THREE.RepeatWrapping;
    cloudNoiseTexture.wrapT = THREE.RepeatWrapping;
    cloudNoiseTexture.magFilter = THREE.LinearFilter;
    cloudNoiseTexture.minFilter = THREE.LinearFilter;
    cloudNoiseTexture.generateMipmaps = false;
    cloudNoiseTexture.needsUpdate = true;
    return cloudNoiseTexture;
}

function buildStars() {
    const rng = createRng(20261219);
    const count = 64; // 12 brighter hero stars + 52 delicate background stars
    const positions = new Float32Array(count * 3);
    const heroes = new Float32Array(count);
    const mags = new Float32Array(count);
    const sizes = new Float32Array(count);
    const colors = new Float32Array(count * 3);
    const phases = new Float32Array(count);
    const speeds = new Float32Array(count);

    const palette = [
        [0.82, 0.91, 1.00], // pale blue-white (B/A stars)
        [0.97, 0.98, 1.00], // pure crisp white
        [1.00, 0.93, 0.80]  // faint warm gold (G/K stars)
    ];

    for (let i = 0; i < count; i++) {
        const isHero = i < 12;
        // Upper 70% of sky (uvY ∈ [0.30, 0.97]) weighted gracefully higher
        const uvX = 0.03 + rng() * 0.94;
        const uvY = isHero
            ? (0.42 + Math.pow(rng(), 0.78) * 0.54)
            : (0.30 + Math.pow(rng(), 0.72) * 0.67);

        positions[i * 3] = uvX * 2 - 1;
        positions[i * 3 + 1] = uvY * 2 - 1;
        positions[i * 3 + 2] = 0;

        heroes[i] = isHero ? 1.0 : 0.0;
        mags[i] = isHero ? (0.78 + rng() * 0.20) : (0.32 + rng() * 0.34);
        sizes[i] = isHero ? (1.30 + rng() * 0.70) : (0.60 + rng() * 0.50);

        const col = isHero
            ? palette[i % palette.length]
            : palette[rng() < 0.55 ? 1 : (rng() < 0.75 ? 0 : 2)];
        colors[i * 3] = col[0];
        colors[i * 3 + 1] = col[1];
        colors[i * 3 + 2] = col[2];

        phases[i] = rng() * Math.PI * 2;
        speeds[i] = isHero ? (0.35 + rng() * 0.55) : (0.45 + rng() * 0.85);
    }

    const geo = new THREE.BufferGeometry();
    geo.setAttribute('position', new THREE.BufferAttribute(positions, 3));
    geo.setAttribute('aHero', new THREE.BufferAttribute(heroes, 1));
    geo.setAttribute('aMag', new THREE.BufferAttribute(mags, 1));
    geo.setAttribute('aSize', new THREE.BufferAttribute(sizes, 1));
    geo.setAttribute('aColor', new THREE.BufferAttribute(colors, 3));
    geo.setAttribute('aPhase', new THREE.BufferAttribute(phases, 1));
    geo.setAttribute('aSpeed', new THREE.BufferAttribute(speeds, 1));

    const mat = new THREE.ShaderMaterial({
        vertexShader: STARS_VERT,
        fragmentShader: STARS_FRAG,
        transparent: true,
        depthTest: false,
        depthWrite: false,
        blending: THREE.AdditiveBlending,
        toneMapped: false,
        uniforms: {
            uTime: { value: 0 },
            uPixelRatio: { value: pixelRatio },
            uNightVisibility: { value: 0 },
            uCloudMask: { value: 1 },
            uMoonIllum: { value: 0.5 },
            uGlobalMoonContrast: { value: 1 },
            uMoonUv: { value: new THREE.Vector2(0.5, 0.7) },
            uMoonExcludeActive: { value: 0 },
            uResolution: { value: new THREE.Vector2(width, height) }
        }
    });

    const pts = new THREE.Points(geo, mat);
    pts.renderOrder = 1;
    pts.frustumCulled = false;
    return pts;
}

function buildRain() {
    const rng = createRng(998877);
    const count = 220;
    const positions = new Float32Array(count * 2 * 3);
    const seeds = new Float32Array(count * 2);
    const tails = new Float32Array(count * 2);
    const speeds = new Float32Array(count * 2);

    for (let i = 0; i < count; i++) {
        const s = rng();
        const spd = 0.78 + rng() * 0.62;
        for (let k = 0; k < 2; k++) {
            const idx = i * 2 + k;
            positions[idx * 3] = 0;
            positions[idx * 3 + 1] = 0;
            positions[idx * 3 + 2] = 0;
            seeds[idx] = s;
            tails[idx] = k;
            speeds[idx] = spd;
        }
    }

    const geo = new THREE.BufferGeometry();
    geo.setAttribute('position', new THREE.BufferAttribute(positions, 3));
    geo.setAttribute('aSeed', new THREE.BufferAttribute(seeds, 1));
    geo.setAttribute('aTail', new THREE.BufferAttribute(tails, 1));
    geo.setAttribute('aSpeed', new THREE.BufferAttribute(speeds, 1));

    const mat = new THREE.ShaderMaterial({
        vertexShader: RAIN_VERT,
        fragmentShader: RAIN_FRAG,
        transparent: true,
        depthTest: false,
        depthWrite: false,
        toneMapped: false,
        uniforms: {
            uTime: { value: 0 },
            uSlant: { value: 0.14 },
            uLength: { value: 0.048 },
            uIntensity: { value: 0.45 },
            uColor: { value: new THREE.Vector3(0.76, 0.85, 0.96) }
        }
    });

    const lines = new THREE.LineSegments(geo, mat);
    lines.renderOrder = 6;
    lines.frustumCulled = false;
    lines.visible = false;
    return lines;
}

function buildDust() {
    const rng = createRng(445566);
    const count = 90;
    const positions = new Float32Array(count * 3);
    const seeds = new Float32Array(count);
    const sizes = new Float32Array(count);

    for (let i = 0; i < count; i++) {
        seeds[i] = rng();
        sizes[i] = 1.6 + rng() * 2.8;
    }

    const geo = new THREE.BufferGeometry();
    geo.setAttribute('position', new THREE.BufferAttribute(positions, 3));
    geo.setAttribute('aSeed', new THREE.BufferAttribute(seeds, 1));
    geo.setAttribute('aSize', new THREE.BufferAttribute(sizes, 1));

    const mat = new THREE.ShaderMaterial({
        vertexShader: DUST_VERT,
        fragmentShader: DUST_FRAG,
        transparent: true,
        depthTest: false,
        depthWrite: false,
        toneMapped: false,
        uniforms: {
            uTime: { value: 0 },
            uPixelRatio: { value: pixelRatio },
            uOpacity: { value: 0.25 },
            uColor: { value: new THREE.Vector3(0.86, 0.72, 0.50) }
        }
    });

    const pts = new THREE.Points(geo, mat);
    pts.renderOrder = 6;
    pts.frustumCulled = false;
    pts.visible = false;
    return pts;
}

function ensureResizeListener() {
    if (resizeBound) return;
    resizeBound = true;
    window.addEventListener('resize', () => {
        updateFrustumMetrics();
        renderNowAndReschedule();
    });
}

function initCanvas2DResources() {
    if (!stars2d) {
        const rng = createRng(987654);
        stars2d = [];
        for (let i = 0; i < 65; i++) {
            const hero = i < 11;
            const temp = rng();
            const color = temp < 0.35 ? '210, 226, 255' : (temp < 0.78 ? '245, 248, 255' : '255, 238, 208');
            stars2d.push({
                x: rng(),
                y: rng() * 0.56,
                r: hero ? (1.2 + rng() * 0.7) : (0.55 + rng() * 0.55),
                baseAlpha: hero ? (0.55 + rng() * 0.35) : (0.22 + rng() * 0.38),
                phase: rng() * Math.PI * 2,
                speed: 0.4 + rng() * 1.1,
                color
            });
        }
    }

    if (!clouds2d) {
        const rng = createRng(424242);
        clouds2d = [];
        for (let i = 0; i < 18; i++) {
            const layer = i < 6 ? 'high' : (i < 12 ? 'mid' : 'low');
            const puffs = [];
            const puffCount = layer === 'high' ? 4 : 6;
            for (let p = 0; p < puffCount; p++) {
                puffs.push({
                    ox: (p / Math.max(1, puffCount - 1) - 0.5) * 1.5 + (rng() - 0.5) * 0.25,
                    oy: (rng() - 0.5) * (layer === 'high' ? 0.14 : 0.34),
                    rx: layer === 'high' ? (0.48 + rng() * 0.35) : (0.28 + rng() * 0.26),
                    ry: layer === 'high' ? (0.10 + rng() * 0.08) : (0.18 + rng() * 0.16)
                });
            }
            clouds2d.push({
                layer,
                x: rng() * 1.4 - 0.2,
                y: layer === 'high' ? (0.12 + rng() * 0.28) : (layer === 'mid' ? (0.20 + rng() * 0.36) : (0.28 + rng() * 0.42)),
                scale: layer === 'high' ? (160 + rng() * 110) : (120 + rng() * 110),
                speed: layer === 'high' ? (0.002 + rng() * 0.002) : (layer === 'mid' ? (0.004 + rng() * 0.003) : (0.006 + rng() * 0.004)),
                puffs
            });
        }
    }

    if (!rain2d) {
        const rng = createRng(13579);
        rain2d = [];
        for (let i = 0; i < 110; i++) {
            rain2d.push({
                x: rng(),
                y: rng(),
                len: 0.025 + rng() * 0.035,
                speed: 0.9 + rng() * 0.7,
                alpha: 0.2 + rng() * 0.35
            });
        }
    }

    if (!moonImg2d) {
        moonImg2d = new Image();
        moonImg2d.onload = () => {
            moonImg2dLoaded = true;
            if (renderBackend === 'canvas2d') {
                renderOnce();
            }
        };
        moonImg2d.onerror = () => {
            moonImg2dLoaded = false;
        };
        moonImg2d.src = './assets/moon_color_2k.jpg';
    }
}

function switchToCanvas2DFallback(reason) {
    if (renderBackend === 'canvas2d') return true;
    try {
        console.warn('[SkyEngine] Falling back to 2D Canvas renderer:', reason);
    } catch (_) { }

    if (renderer) {
        try {
            renderer.dispose();
        } catch (_) { }
        renderer = null;
    }
    scene = null;
    camera = null;
    skyMesh = null;
    starsPoints = null;
    sunGroup = null;
    sunMesh = null;
    sunCoronaMesh = null;
    moonGroup = null;
    moonMesh = null;
    moonHaloMesh = null;
    moonSunLight = null;
    moonEarthLight = null;
    moonAmbientLight = null;
    cloudMesh = null;
    foregroundCloudMesh = null;
    rainLines = null;
    dustPoints = null;

    const currentCanvas = document.getElementById('skyCanvas');
    if (!currentCanvas || !currentCanvas.parentNode) {
        return false;
    }

    // Replace the <canvas> node because a canvas that attempted WebGL returns null for getContext('2d').
    const freshCanvas = document.createElement('canvas');
    freshCanvas.id = 'skyCanvas';
    currentCanvas.parentNode.replaceChild(freshCanvas, currentCanvas);
    canvas = freshCanvas;

    ctx2d = canvas.getContext('2d');
    if (!ctx2d) {
        renderBackend = 'none';
        return false;
    }

    renderBackend = 'canvas2d';
    contextLost = false;
    initialized = true;
    initCanvas2DResources();
    updateFrustumMetrics();
    ensureResizeListener();
    return true;
}

function initThree() {
    if (initialized) return renderBackend !== 'none';
    canvas = document.getElementById('skyCanvas');
    if (!canvas) return false;

    try {
        // Probe WebGL availability cleanly before constructing Three.js renderer
        renderer = new THREE.WebGLRenderer({
            canvas,
            antialias: false,
            alpha: false,
            powerPreference: 'low-power',
            stencil: false,
            depth: true,
            preserveDrawingBuffer: false
        });

        const gl = renderer.getContext();
        if (!gl || (gl.isContextLost && gl.isContextLost())) {
            throw new Error('WebGL context unavailable or lost');
        }

        renderer.outputColorSpace = THREE.SRGBColorSpace;
        renderer.toneMapping = THREE.ACESFilmicToneMapping;
        renderer.toneMappingExposure = 1.05;

        scene = new THREE.Scene();
        camera = new THREE.PerspectiveCamera(CAMERA_FOV_DEG, 16 / 9, 0.1, 100);
        camera.position.set(0, 0, CAMERA_Z);

        // Layer 0: Rayleigh + Mie Atmospheric Sky Dome
        const skyGeo = new THREE.PlaneGeometry(2, 2);
        const skyMat = new THREE.ShaderMaterial({
            vertexShader: FULLSCREEN_VERT,
            fragmentShader: SKY_DOME_FRAG,
            depthTest: false,
            depthWrite: false,
            toneMapped: false,
            uniforms: {
                uSkyTop: { value: new THREE.Vector3(0.02, 0.04, 0.10) },
                uSkyMid: { value: new THREE.Vector3(0.04, 0.07, 0.16) },
                uSkyHoriz: { value: new THREE.Vector3(0.06, 0.11, 0.23) },
                uSunUv: { value: new THREE.Vector2(0.5, 0.7) },
                uMoonUv: { value: new THREE.Vector2(0.5, 0.7) },
                uResolution: { value: new THREE.Vector2(width, height) },
                uSunAlt: { value: -20 },
                uSunVisible: { value: 0 },
                uMoonVisible: { value: 0 },
                uMoonIllum: { value: 0.5 },
                uCloudCover: { value: 0 },
                uNightFactor: { value: 1 },
                uVisibilityFog: { value: 0 },
                uDustFactor: { value: 0 },
                uLightning: { value: 0 },
                uBright: { value: 0.05 }
            }
        });
        skyMesh = new THREE.Mesh(skyGeo, skyMat);
        skyMesh.renderOrder = 0;
        skyMesh.frustumCulled = false;
        scene.add(skyMesh);

        // Layer 1: Realistic City Pinpoint Stars
        starsPoints = buildStars();
        scene.add(starsPoints);

        // Layer 2 & 3: 3D Sun Group (Corona Plane behind + Animated Granulation Sphere)
        sunGroup = new THREE.Group();
        const sunRadius = 4.13 * 0.105;

        const sunCoronaGeo = new THREE.PlaneGeometry(sunRadius * 11.5, sunRadius * 11.5);
        const sunCoronaMat = new THREE.ShaderMaterial({
            vertexShader: MOON_HALO_VERT,
            fragmentShader: SUN_CORONA_FRAG,
            transparent: true,
            depthTest: false,
            depthWrite: false,
            blending: THREE.AdditiveBlending,
            toneMapped: false,
            uniforms: {
                uTime: { value: 0 },
                uWarmth: { value: 0.2 },
                uCloudCover: { value: 0 },
                uOpacity: { value: 1 }
            }
        });
        sunCoronaMesh = new THREE.Mesh(sunCoronaGeo, sunCoronaMat);
        sunCoronaMesh.position.z = -0.35;
        sunCoronaMesh.renderOrder = 3;
        sunGroup.add(sunCoronaMesh);

        const sunGeo = new THREE.SphereGeometry(sunRadius, 64, 64);
        const sunMat = new THREE.ShaderMaterial({
            vertexShader: SUN_SURFACE_VERT,
            fragmentShader: SUN_SURFACE_FRAG,
            transparent: true,
            depthTest: true,
            depthWrite: true,
            toneMapped: false,
            uniforms: {
                uTime: { value: 0 },
                uWarmth: { value: 0.2 },
                uCloudCover: { value: 0 },
                uOpacity: { value: 1 }
            }
        });
        sunMesh = new THREE.Mesh(sunGeo, sunMat);
        sunMesh.renderOrder = 4;
        sunGroup.add(sunMesh);
        sunGroup.visible = false;
        scene.add(sunGroup);

        // Layer 3 & 4: 3D Moon Group (Smooth Halo behind + High-Seg NASA LRO Sphere)
        moonGroup = new THREE.Group();
        const moonRadius = 4.13 * 0.145;

        const moonHaloSize = moonRadius * 5.6;
        const moonHaloGeo = new THREE.PlaneGeometry(moonHaloSize, moonHaloSize);
        const moonHaloMat = new THREE.ShaderMaterial({
            vertexShader: MOON_HALO_VERT,
            fragmentShader: MOON_HALO_FRAG,
            transparent: true,
            depthTest: false,
            depthWrite: false,
            blending: THREE.AdditiveBlending,
            toneMapped: false,
            uniforms: {
                uOpacity: { value: 1 },
                uIllum: { value: 0.5 },
                uCloudScatter: { value: 0 },
                uDiscUvRadius: { value: (moonRadius * 2) / moonHaloSize }
            }
        });
        moonHaloMesh = new THREE.Mesh(moonHaloGeo, moonHaloMat);
        moonHaloMesh.position.z = -0.5;
        moonHaloMesh.renderOrder = 3;
        moonGroup.add(moonHaloMesh);

        const texLoader = new THREE.TextureLoader();
        const maxAniso = Math.min(8, renderer.capabilities.getMaxAnisotropy() || 1);

        const colorTex = texLoader.load('./assets/moon_color_2k.jpg', () => {
            if (isPaused && renderBackend === 'webgl') renderOnce();
        });
        colorTex.colorSpace = THREE.SRGBColorSpace;
        colorTex.anisotropy = maxAniso;

        const bumpTex = texLoader.load('./assets/moon_bump_2k.jpg', () => {
            if (isPaused && renderBackend === 'webgl') renderOnce();
        });
        bumpTex.anisotropy = maxAniso;

        const moonGeo = new THREE.SphereGeometry(moonRadius, 96, 96);
        const moonMat = new THREE.MeshStandardMaterial({
            map: colorTex,
            bumpMap: bumpTex,
            bumpScale: 0.042,
            roughness: 0.94,
            metalness: 0.0,
            transparent: true,
            opacity: 1.0
        });
        // Gently soften grazing edge transition on the lit lunar limb so it blends seamlessly into the halo
        moonMat.onBeforeCompile = (shader) => {
            shader.fragmentShader = shader.fragmentShader.replace(
                '#include <dithering_fragment>',
                `
                float _limbDot = clamp(dot(normalize(normal), normalize(vViewPosition)), 0.0, 1.0);
                float _litLuma = dot(gl_FragColor.rgb, vec3(0.299, 0.587, 0.114));
                float _limbLift = pow(1.0 - _limbDot, 2.2) * smoothstep(0.08, 0.45, _litLuma) * 0.14;
                gl_FragColor.rgb += vec3(0.76, 0.85, 0.98) * _limbLift;
                #include <dithering_fragment>
                `
            );
        };
        moonMesh = new THREE.Mesh(moonGeo, moonMat);
        moonMesh.renderOrder = 4;
        // Rotate so NASA LRO's Near Side (u=0.5) faces the viewer
        moonMesh.rotation.y = -Math.PI * 0.5;
        moonGroup.add(moonMesh);

        // Physical lighting ONLY affects MeshStandardMaterial (the 3D Moon sphere)
        moonSunLight = new THREE.DirectionalLight(0xfff8ee, 3.2);
        moonSunLight.position.set(10, 1, 10);
        moonSunLight.target = moonGroup;
        scene.add(moonSunLight);

        // Subtle cool-blue Earthshine bounce (~3-4% dark-side volume)
        moonEarthLight = new THREE.HemisphereLight(0x4f74b0, 0x162540, 0.11);
        scene.add(moonEarthLight);
        moonAmbientLight = new THREE.AmbientLight(0x5e84be, 0.045);
        scene.add(moonAmbientLight);

        moonGroup.visible = false;
        scene.add(moonGroup);

        // Layer 4: Seamless Pre-Baked 512x512 Cloud Texture + Layered Cloud Shader
        const cloudTex = buildCloudNoiseTexture();
        const cloudGeo = new THREE.PlaneGeometry(2, 2);
        const cloudMat = new THREE.ShaderMaterial({
            vertexShader: FULLSCREEN_VERT,
            fragmentShader: VOLUMETRIC_CLOUDS_FRAG,
            transparent: true,
            depthTest: false,
            depthWrite: false,
            toneMapped: false,
            uniforms: {
                uCloudTex: { value: cloudTex },
                uTime: { value: 0 },
                uWind: { value: 8 },
                uResolution: { value: new THREE.Vector2(width, height) },
                uLightUv: { value: new THREE.Vector2(0.5, 0.7) },
                uLightStrength: { value: 0.7 },
                uLightColor: { value: new THREE.Vector3(1, 0.9, 0.7) },
                uCloudLit: { value: new THREE.Vector3(0.95, 0.96, 0.98) },
                uCloudShadow: { value: new THREE.Vector3(0.72, 0.78, 0.86) },
                uCoverLow: { value: 0 },
                uCoverMid: { value: 0 },
                uCoverHigh: { value: 0 },
                uCoverTotal: { value: 0 },
                uWispyMode: { value: 0 },
                uWispyOpacity: { value: 0 },
                uVisibilityFog: { value: 0 },
                uDustFactor: { value: 0 },
                uStormFactor: { value: 0 },
                uLightning: { value: 0 },
                uBright: { value: 0.5 },
                uNightFactor: { value: 0 },
                uMoonIllum: { value: 0 }
            }
        });
        cloudMesh = new THREE.Mesh(cloudGeo, cloudMat);
        cloudMesh.renderOrder = 2;
        cloudMesh.frustumCulled = false;
        cloudMesh.visible = false;
        scene.add(cloudMesh);

        // Layer 5: Translucent Foreground Cloud Veil drifting strictly IN FRONT of Sun/Moon
        const fgCloudGeo = new THREE.PlaneGeometry(2, 2);
        const fgCloudMat = new THREE.ShaderMaterial({
            vertexShader: FULLSCREEN_VERT,
            fragmentShader: FOREGROUND_CLOUD_VEIL_FRAG,
            transparent: true,
            depthTest: false,
            depthWrite: false,
            toneMapped: false,
            uniforms: {
                uCloudTex: { value: cloudTex },
                uTime: { value: 0 },
                uWind: { value: 8 },
                uResolution: { value: new THREE.Vector2(width, height) },
                uTargetUv: { value: new THREE.Vector2(0.5, 0.7) },
                uTargetStrength: { value: 0.5 },
                uNightFactor: { value: 0 },
                uCloudFactor: { value: 0 },
                uCloudLit: { value: new THREE.Vector3(0.96, 0.97, 0.99) },
                uCloudShadow: { value: new THREE.Vector3(0.72, 0.78, 0.86) },
                uLightColor: { value: new THREE.Vector3(1.0, 0.95, 0.86) }
            }
        });
        foregroundCloudMesh = new THREE.Mesh(fgCloudGeo, fgCloudMat);
        foregroundCloudMesh.renderOrder = 5;
        foregroundCloudMesh.frustumCulled = false;
        foregroundCloudMesh.visible = false;
        scene.add(foregroundCloudMesh);

        // Layer 6: GPU Weather Particles
        rainLines = buildRain();
        scene.add(rainLines);

        dustPoints = buildDust();
        scene.add(dustPoints);

        renderBackend = 'webgl';
        updateFrustumMetrics();
        ensureResizeListener();

        // Pre-compile shaders inside try/catch to detect broken Win10 GPU drivers immediately
        renderer.compile(scene, camera);
        const glErr = gl.getError();
        if (glErr === gl.CONTEXT_LOST_WEBGL) {
            throw new Error('CONTEXT_LOST_WEBGL during compile');
        }

        canvas.addEventListener('webglcontextlost', (e) => {
            e.preventDefault();
            contextLost = true;
            stopLoop();
            switchToCanvas2DFallback('webglcontextlost');
            if (!isPaused) startLoop();
        });

        canvas.addEventListener('webglcontextrestored', () => {
            contextLost = false;
            forceTelemetry = true;
            if (!isPaused) startLoop();
        });

        initialized = true;
        return true;
    } catch (err) {
        return switchToCanvas2DFallback(err);
    }
}

function getEffectiveSceneValues() {
    const now = new Date();
    const p = state.preview;
    const astro = window.Astronomy;

    const sunPos = p
        ? { altitudeDeg: p.sunAltDeg, azimuthDeg: p.sunAzDeg }
        : astro.getSunPosition(now, state.lat, state.lon);

    const moonPos = p && p.moonAltDeg !== undefined
        ? { altitudeDeg: p.moonAltDeg, azimuthDeg: p.moonAzDeg, parallacticAngle: 0 }
        : astro.getMoonPosition(now, state.lat, state.lon);

    const realIllum = astro.getMoonIllumination(now);
    const moonFraction = p && p.moonFraction !== undefined ? p.moonFraction : realIllum.fraction;
    const moonPhase = p && p.moonPhase !== undefined ? p.moonPhase : realIllum.phase;
    const moonAngle = p && p.moonAngle !== undefined ? p.moonAngle : realIllum.angle;

    const cloudCover = clamp(state.cloudCover ?? 0, 0, 100);
    const cloudLow = clamp(state.cloudCoverLow ?? 0, 0, 100);
    const cloudMid = clamp(state.cloudCoverMid ?? 0, 0, 100);
    const cloudHigh = clamp(state.cloudCoverHigh ?? 0, 0, 100);
    const visibility = Math.max(100, state.visibility ?? 24000);
    const weatherCode = state.weatherCode ?? 0;
    const windSpeed = state.windSpeed ?? 8;

    return {
        sunAltDeg: sunPos.altitudeDeg,
        sunAzDeg: sunPos.azimuthDeg,
        moonAltDeg: moonPos.altitudeDeg,
        moonAzDeg: moonPos.azimuthDeg,
        parallacticAngle: moonPos.parallacticAngle || 0,
        moonFraction,
        moonPhase,
        moonAngle,
        moonVisibleOverride: p && p.moonVisible !== undefined ? p.moonVisible : undefined,
        cloudCover,
        cloudLow,
        cloudMid,
        cloudHigh,
        visibility,
        weatherCode,
        windSpeed
    };
}

function emitSceneTelemetry(s, palette, sunScreen, moonScreen, moonActive, sunWarmth, nowMs) {
    if (!onSceneUpdateCb || (!forceTelemetry && nowMs - lastTelemetryTs < TELEMETRY_INTERVAL_MS)) {
        return;
    }
    lastTelemetryTs = nowMs;
    forceTelemetry = false;

    let themeClass = 'theme-night';
    if (s.sunAltDeg >= 8 && !palette.isStorm) themeClass = 'theme-day';
    else if (s.sunAltDeg >= -5) themeClass = 'theme-dusk';

    let cRgb = [125, 170, 235];
    let glowX = 50;
    let glowY = 22;
    let intensity = 0.22;

    if (s.sunAltDeg > -4) {
        cRgb = lerpRgb([255, 244, 220], [255, 178, 96], sunWarmth);
        glowX = sunScreen.xPct;
        glowY = sunScreen.yPct;
        intensity = clamp(smoothstep(-4, 14, s.sunAltDeg) * 0.92 * (1 - (s.cloudCover / 100) * 0.45), 0.28, 0.95);
    } else if (moonActive) {
        cRgb = [206, 224, 255];
        glowX = moonScreen.xPct;
        glowY = moonScreen.yPct;
        intensity = clamp(s.moonFraction * 0.72 * (1 - (s.cloudCover / 100) * 0.40), 0.16, 0.72);
    }

    // Direction from celestial body toward right-side HUD (approx 86%, 48%)
    const dx = 86 - glowX;
    const dy = 48 - glowY;
    const dist = Math.hypot(dx, dy) || 1;
    const nx = dx / dist;
    const ny = dy / dist;
    const shadowAngleDeg = Math.round((Math.atan2(nx, -ny) * 180) / Math.PI);
    const shadowX = Number((nx * 14).toFixed(1));
    const shadowY = Number((ny * 12 + 8).toFixed(1));

    onSceneUpdateCb(themeClass, {
        sunAltDeg: s.sunAltDeg,
        moonAltDeg: s.moonAltDeg,
        moonFraction: s.moonFraction,
        moonPhase: s.moonPhase,
        moonVisibleOverride: s.moonVisibleOverride,
        renderBackend,
        celestialLight: {
            r: Math.round(cRgb[0]),
            g: Math.round(cRgb[1]),
            b: Math.round(cRgb[2]),
            glowX: Number(glowX.toFixed(1)),
            glowY: Number(glowY.toFixed(1)),
            intensity: Number(intensity.toFixed(2)),
            shadowAngleDeg,
            shadowX,
            shadowY,
            hudTint: themeClass === 'theme-day'
                ? `rgba(${Math.round(cRgb[0])}, ${Math.round(cRgb[1])}, ${Math.round(cRgb[2])}, 0.10)`
                : `rgba(${Math.round(cRgb[0])}, ${Math.round(cRgb[1])}, ${Math.round(cRgb[2])}, ${(intensity * 0.08).toFixed(3)})`
        }
    });
}

function drawMoon2D(ctx, cx, cy, radius, moonFraction, moonPhase, moonOpacity, cloudCover, parallaxAngle) {
    const haloRadius = radius * (3.1 + moonFraction * 1.4);
    const haloAlpha = clamp((0.18 + moonFraction * 0.28) * moonOpacity * (1 + (cloudCover / 100) * 0.25), 0.08, 0.45);
    const halo = ctx.createRadialGradient(cx, cy, radius * 0.85, cx, cy, haloRadius);
    halo.addColorStop(0, `rgba(210, 226, 255, ${haloAlpha.toFixed(3)})`);
    halo.addColorStop(0.45, `rgba(148, 182, 238, ${(haloAlpha * 0.36).toFixed(3)})`);
    halo.addColorStop(1, 'rgba(90, 128, 198, 0)');
    ctx.save();
    ctx.fillStyle = halo;
    ctx.beginPath();
    ctx.arc(cx, cy, haloRadius, 0, Math.PI * 2);
    ctx.fill();
    ctx.restore();

    const size = Math.ceil(radius * 2 + 8);
    if (!moonOffscreen2d) {
        moonOffscreen2d = document.createElement('canvas');
    }
    if (moonOffscreen2d.width !== size || moonOffscreen2d.height !== size) {
        moonOffscreen2d.width = size;
        moonOffscreen2d.height = size;
    }
    const mc = moonOffscreen2d.getContext('2d');
    if (!mc) return;
    mc.clearRect(0, 0, size, size);

    const mx = size / 2;
    const my = size / 2;

    mc.save();
    mc.beginPath();
    mc.arc(mx, my, radius, 0, Math.PI * 2);
    mc.clip();

    if (moonImg2dLoaded && moonImg2d && moonImg2d.naturalWidth > 0) {
        // Center the near side (middle half horizontally) of equirectangular moon_color_2k.jpg
        const sw = moonImg2d.naturalWidth * 0.5;
        const sx = moonImg2d.naturalWidth * 0.25;
        const sh = moonImg2d.naturalHeight;
        mc.drawImage(moonImg2d, sx, 0, sw, sh, mx - radius, my - radius, radius * 2, radius * 2);
    } else {
        const discGrad = mc.createRadialGradient(mx - radius * 0.25, my - radius * 0.25, radius * 0.1, mx, my, radius);
        discGrad.addColorStop(0, '#f4f6fa');
        discGrad.addColorStop(0.65, '#c8d0dc');
        discGrad.addColorStop(1, '#98a3b4');
        mc.fillStyle = discGrad;
        mc.fillRect(mx - radius, my - radius, radius * 2, radius * 2);
    }

    // Apply physical phase shadow with subtle Earthshine
    const phase = ((moonPhase % 1) + 1) % 1;
    const isWaxing = phase <= 0.5;
    const f = clamp(moonFraction, 0, 1);

    if (f < 0.985) {
        // Draw dark mask over the unlit hemisphere, preserving subtle blue-slate Earthshine
        const k = clamp(1 - 2 * f, -1, 1); // +1 near new moon, 0 at quarter, -1 near full
        mc.save();
        mc.translate(mx, my);
        if (parallaxAngle) mc.rotate(parallaxAngle * 0.25);

        mc.beginPath();
        if (isWaxing) {
            // Left half is dark (shadow semicircle on left); ellipse bulges right when k > 0 (crescent)
            mc.arc(0, 0, radius + 1, Math.PI * 0.5, Math.PI * 1.5, false);
            mc.ellipse(0, 0, Math.abs(k) * radius, radius + 1, 0, Math.PI * 1.5, Math.PI * 0.5, k < 0);
        } else {
            // Right half is dark (shadow semicircle on right); ellipse bulges left when k > 0 (crescent)
            mc.arc(0, 0, radius + 1, -Math.PI * 0.5, Math.PI * 0.5, false);
            mc.ellipse(0, 0, Math.abs(k) * radius, radius + 1, 0, Math.PI * 0.5, -Math.PI * 0.5, k < 0);
        }
        mc.closePath();
        mc.fillStyle = 'rgba(10, 18, 34, 0.88)';
        mc.fill();

        // Soft feathered terminator glow
        mc.strokeStyle = 'rgba(10, 18, 34, 0.35)';
        mc.lineWidth = Math.max(2, radius * 0.10);
        mc.stroke();
        mc.restore();
    }

    mc.restore();

    ctx.save();
    ctx.globalAlpha = clamp(moonOpacity * (1 - clamp((cloudCover - 30) / 110, 0, 0.55)), 0, 1);
    ctx.drawImage(moonOffscreen2d, cx - mx, cy - my);
    ctx.restore();
}

function renderCanvas2D(dtSec, nowMs) {
    if (!ctx2d || !canvas) return;
    if (!stars2d || !clouds2d || !rain2d) initCanvas2DResources();

    const w = canvas.width;
    const h = canvas.height;
    if (w <= 0 || h <= 0) return;

    animTime += dtSec;
    const s = getEffectiveSceneValues();

    // WMO Consistency Rule: ensure overcast (wmo=3) and partly cloudy (wmo=2) never render blank
    let effectiveCloud = s.cloudCover;
    if (s.weatherCode === 3) effectiveCloud = Math.max(effectiveCloud, 75);
    else if (s.weatherCode === 2) effectiveCloud = Math.max(effectiveCloud, 40);

    const palette = computeSkyPalette(s.sunAltDeg, effectiveCloud, s.weatherCode, s.visibility, s.windSpeed);
    const nightFactor = 1.0 - smoothstep(-11.5, -2.5, s.sunAltDeg);
    const sunScreen = projectCelestialToScreenPct(s.sunAzDeg, s.sunAltDeg);
    const moonScreen = projectCelestialToScreenPct(s.moonAzDeg, s.moonAltDeg);
    const sunActive = s.sunAltDeg > -4.0;
    const sunOpacity = sunActive ? smoothstep(-4.0, 0.8, s.sunAltDeg) : 0.0;
    const sunWarmth = 1.0 - smoothstep(1.0, 22.0, s.sunAltDeg);
    const moonQualifies = s.moonVisibleOverride !== undefined
        ? (s.moonVisibleOverride && s.moonFraction >= 0.03)
        : (s.moonAltDeg > 0 && s.moonFraction >= 0.03);
    const moonDayFade = s.moonVisibleOverride === true ? 1.0 : (1.0 - smoothstep(1.0, 8.0, s.sunAltDeg));
    const moonOpacity = moonQualifies ? moonDayFade * smoothstep(0.0, 2.5, Math.max(0.1, s.moonAltDeg)) : 0.0;
    const moonActive = moonOpacity > 0.01;

    const toRgb = (arr, a = 1) => `rgba(${Math.round(arr[0])}, ${Math.round(arr[1])}, ${Math.round(arr[2])}, ${a})`;

    // 1. Sky vertical gradient
    const skyGrad = ctx2d.createLinearGradient(0, 0, 0, h);
    skyGrad.addColorStop(0, toRgb(palette.top));
    skyGrad.addColorStop(0.56, toRgb(palette.mid));
    skyGrad.addColorStop(1, toRgb(palette.hor));
    ctx2d.fillStyle = skyGrad;
    ctx2d.fillRect(0, 0, w, h);

    // Subtle atmospheric moonlight scatter glow behind moon
    const sunX = (sunScreen.xPct / 100) * w;
    const sunY = (sunScreen.yPct / 100) * h;
    const moonX = (moonScreen.xPct / 100) * w;
    const moonY = (moonScreen.yPct / 100) * h;

    if (moonActive && nightFactor > 0.05) {
        const scR = Math.max(w, h) * 0.45;
        const sc = ctx2d.createRadialGradient(moonX, moonY, 0, moonX, moonY, scR);
        sc.addColorStop(0, `rgba(116, 152, 214, ${(0.22 * s.moonFraction * nightFactor).toFixed(3)})`);
        sc.addColorStop(0.5, `rgba(60, 92, 150, ${(0.08 * s.moonFraction * nightFactor).toFixed(3)})`);
        sc.addColorStop(1, 'rgba(20, 36, 72, 0)');
        ctx2d.fillStyle = sc;
        ctx2d.fillRect(0, 0, w, h);
    }

    // 2. Subtle multi-magnitude city stars (masked behind clouds & dimmed near moon glare)
    const starGlobal = nightFactor * Math.max(0, 1 - s.cloudCover / 65);
    if (starGlobal > 0.02 && stars2d) {
        const glareR = Math.min(w, h) * (0.20 + s.moonFraction * 0.14);
        for (const st of stars2d) {
            const sx = st.x * w;
            const sy = st.y * h;
            const horizFade = 1.0 - smoothstep(0.24, 0.56, st.y);
            let moonDim = 1;
            if (moonActive) {
                const dist = Math.hypot(sx - moonX, sy - moonY);
                moonDim = lerp(1, 0.12, s.moonFraction * (1 - smoothstep(0, glareR, dist)));
            }
            const twinkle = 0.72 + 0.28 * Math.sin(animTime * st.speed + st.phase);
            const alpha = st.baseAlpha * starGlobal * horizFade * moonDim * twinkle;
            if (alpha <= 0.02) continue;
            ctx2d.fillStyle = `rgba(${st.color}, ${alpha.toFixed(3)})`;
            ctx2d.beginPath();
            ctx2d.arc(sx, sy, st.r * Math.max(0.7, pixelRatio), 0, Math.PI * 2);
            ctx2d.fill();
        }
    }

    // 3. 2D Sun during daytime
    if (sunActive) {
        const sunR = Math.min(w, h) * 0.052;
        const cloudDim = 1 - clamp((s.cloudCover - 20) / 100, 0, 0.72);
        const coronaR = sunR * 5.2;
        const coreCol = lerpRgb([255, 250, 232], [255, 198, 120], sunWarmth);
        const glowCol = lerpRgb([255, 234, 186], [255, 146, 68], sunWarmth);

        const corona = ctx2d.createRadialGradient(sunX, sunY, sunR * 0.3, sunX, sunY, coronaR);
        corona.addColorStop(0, toRgb(coreCol, 0.78 * sunOpacity * cloudDim));
        corona.addColorStop(0.28, toRgb(glowCol, 0.34 * sunOpacity * cloudDim));
        corona.addColorStop(1, toRgb(glowCol, 0));
        ctx2d.fillStyle = corona;
        ctx2d.beginPath();
        ctx2d.arc(sunX, sunY, coronaR, 0, Math.PI * 2);
        ctx2d.fill();

        const disc = ctx2d.createRadialGradient(sunX, sunY, 0, sunX, sunY, sunR);
        disc.addColorStop(0, `rgba(255, 255, 248, ${(0.96 * sunOpacity * cloudDim).toFixed(3)})`);
        disc.addColorStop(0.78, toRgb(coreCol, 0.88 * sunOpacity * cloudDim));
        disc.addColorStop(1, toRgb(glowCol, 0));
        ctx2d.fillStyle = disc;
        ctx2d.beginPath();
        ctx2d.arc(sunX, sunY, sunR * 1.15, 0, Math.PI * 2);
        ctx2d.fill();
    }

    // 4. 2D Moon from moon_color_2k.jpg with accurate phase shadow
    if (moonActive) {
        const moonR = Math.min(w, h) * 0.072;
        drawMoon2D(ctx2d, moonX, moonY, moonR, s.moonFraction, s.moonPhase, moonOpacity, s.cloudCover, s.parallacticAngle || 0);
    }

    // 5. Layered drifting clouds (zero when cloudCover < 5%)
    const hasClouds = s.cloudCover >= 5;
    if (hasClouds && clouds2d) {
        const isWispy = s.cloudCover < 15;
        const density = isWispy ? lerp(0.08, 0.16, (s.cloudCover - 5) / 10) : clamp(s.cloudCover / 100, 0.18, 0.92);
        const litCol = palette.bright > 0.35
            ? lerpRgb([244, 246, 250], [255, 214, 174], sunWarmth * 0.55)
            : (moonActive ? [132, 152, 184] : [64, 78, 102]);
        const shadowCol = palette.bright > 0.35 ? [146, 160, 182] : [26, 36, 56];

        const windScale = 0.6 + clamp(s.windSpeed / 20, 0, 2.2);
        const activeCount = isWispy ? 5 : Math.min(clouds2d.length, Math.round(5 + density * 13));
        for (let i = 0; i < activeCount; i++) {
            const c = clouds2d[i];
            const driftX = ((c.x + animTime * c.speed * windScale) % 1.6 + 1.6) % 1.6 - 0.3;
            const cx = driftX * w;
            const cy = c.y * h;
            const sc = c.scale * (w / 1280);
            const alpha = density * (c.layer === 'high' ? 0.34 : (c.layer === 'mid' ? 0.42 : 0.48));
            for (const p of c.puffs) {
                const px = cx + p.ox * sc;
                const py = cy + p.oy * sc;
                const prx = p.rx * sc;
                const pry = p.ry * sc;
                ctx2d.save();
                ctx2d.translate(px, py);
                ctx2d.scale(prx, pry);
                const cg = ctx2d.createRadialGradient(0, -0.22, 0.05, 0, 0, 1);
                cg.addColorStop(0, toRgb(litCol, alpha));
                cg.addColorStop(0.65, toRgb(shadowCol, alpha * 0.65));
                cg.addColorStop(1, toRgb(shadowCol, 0));
                ctx2d.fillStyle = cg;
                ctx2d.beginPath();
                ctx2d.arc(0, 0, 1, 0, Math.PI * 2);
                ctx2d.fill();
                ctx2d.restore();
            }
        }
    }

    // 6. Weather haze / fog / dust / rain / lightning
    if (palette.isFog || palette.isDust) {
        const veilAlpha = palette.isFog ? clamp(1 - s.visibility / 4000, 0.14, 0.52) : 0.22;
        const veilCol = palette.isDust ? (palette.bright > 0.35 ? [204, 166, 118] : [76, 58, 42]) : [196, 208, 222];
        const vg = ctx2d.createLinearGradient(0, h * 0.25, 0, h);
        vg.addColorStop(0, toRgb(veilCol, 0));
        vg.addColorStop(1, toRgb(veilCol, veilAlpha));
        ctx2d.fillStyle = vg;
        ctx2d.fillRect(0, 0, w, h);
    }

    if ((palette.isRain || palette.isStorm) && rain2d) {
        const slant = 0.06 + clamp(s.windSpeed / 120, 0, 0.18);
        ctx2d.save();
        ctx2d.lineWidth = Math.max(1, pixelRatio * 1.1);
        for (const d of rain2d) {
            const ry = ((d.y + animTime * d.speed) % 1.1) - 0.05;
            const rx = ((d.x - animTime * d.speed * slant) % 1 + 1) % 1;
            const x1 = rx * w;
            const y1 = ry * h;
            const x2 = x1 - d.len * h * slant;
            const y2 = y1 + d.len * h;
            ctx2d.strokeStyle = `rgba(195, 220, 248, ${(d.alpha * (palette.bright > 0.4 ? 0.65 : 0.85)).toFixed(3)})`;
            ctx2d.beginPath();
            ctx2d.moveTo(x1, y1);
            ctx2d.lineTo(x2, y2);
            ctx2d.stroke();
        }
        ctx2d.restore();
    }

    if (palette.isStorm) {
        if (animTime >= nextLightningAt) {
            lightningStrength = 0.55;
            nextLightningAt = animTime + 5.5 + Math.random() * 8;
        }
        if (lightningStrength > 0.01) {
            ctx2d.fillStyle = `rgba(220, 236, 255, ${(lightningStrength * 0.28).toFixed(3)})`;
            ctx2d.fillRect(0, 0, w, h);
            lightningStrength *= 0.82;
        }
    } else {
        lightningStrength = 0;
    }

    if (palette.isRain || palette.isStorm) {
        currentFrameIntervalMs = FPS_STORM_INTERVAL_MS;
    } else if (hasClouds || palette.isDust) {
        currentFrameIntervalMs = FPS_CLOUD_INTERVAL_MS;
    } else {
        currentFrameIntervalMs = FPS_CLEAR_INTERVAL_MS;
    }

    emitSceneTelemetry(s, palette, sunScreen, moonScreen, moonActive, sunWarmth, nowMs);
}

function updateAndRender(dtSec, nowMs) {
    if (!initialized || contextLost) return;
    if (renderBackend === 'canvas2d') {
        renderCanvas2D(dtSec, nowMs);
        return;
    }
    if (renderBackend !== 'webgl' || !renderer || !scene || !camera) return;

    animTime += dtSec;
    const s = getEffectiveSceneValues();

    // WMO Consistency Rule: ensure overcast (wmo=3) and partly cloudy (wmo=2) never render blank
    let effectiveCloud = s.cloudCover;
    if (s.weatherCode === 3) effectiveCloud = Math.max(effectiveCloud, 75);
    else if (s.weatherCode === 2) effectiveCloud = Math.max(effectiveCloud, 40);

    const palette = computeSkyPalette(s.sunAltDeg, effectiveCloud, s.weatherCode, s.visibility, s.windSpeed);

    // Visibility gating rules
    const nightFactor = 1.0 - smoothstep(-11.5, -2.5, s.sunAltDeg);
    const sunScreen = projectCelestialToScreenPct(s.sunAzDeg, s.sunAltDeg);
    const moonScreen = projectCelestialToScreenPct(s.moonAzDeg, s.moonAltDeg);
    const sunUvX = sunScreen.xPct / 100;
    const sunUvY = 1 - sunScreen.yPct / 100;
    const moonUvX = moonScreen.xPct / 100;
    const moonUvY = 1 - moonScreen.yPct / 100;

    const sunActive = s.sunAltDeg > -2.0;
    const sunOpacity = sunActive ? smoothstep(-2.0, 0.8, s.sunAltDeg) : 0.0;
    const sunWarmth = 1.0 - smoothstep(0.0, 14.0, s.sunAltDeg);

    const moonQualifies = s.moonVisibleOverride !== undefined
        ? (s.moonVisibleOverride && s.moonFraction >= 0.03)
        : (s.moonAltDeg > 0 && s.moonFraction >= 0.03);
    const moonDayFade = s.moonVisibleOverride === true
        ? 1.0
        : (1.0 - smoothstep(1.0, 8.0, s.sunAltDeg));
    const moonOpacity = moonQualifies ? moonDayFade * smoothstep(0.0, 2.5, Math.max(0.1, s.moonAltDeg)) : 0.0;
    const moonActive = moonOpacity > 0.01;

    // Weather intensity factors
    const visFog = s.visibility < 4000
        ? clamp((4000 - s.visibility) / 3400, 0, 1)
        : ((s.weatherCode === 45 || s.weatherCode === 48) ? 0.82 : 0);
    const dustFactor = s.weatherCode === 999
        ? 0.82
        : (!palette.isRain && !palette.isStorm && !palette.isFog && s.windSpeed > 28 ? clamp((s.windSpeed - 26) / 28, 0, 0.65) : 0);

    // Thunderstorm lightning trigger
    if (palette.isStorm && !isPaused) {
        if (animTime >= nextLightningAt) {
            lightningStrength = 0.85 + Math.random() * 0.25;
            nextLightningAt = animTime + 4.5 + Math.random() * 8.5;
        }
        lightningStrength *= Math.pow(0.03, dtSec);
        if (lightningStrength < 0.01) lightningStrength = 0;
    } else {
        lightningStrength = 0;
    }

    // 1. Update Sky Dome
    const su = skyMesh.material.uniforms;
    su.uSkyTop.value.copy(rgbToLinearVec(palette.top, tmpTop));
    su.uSkyMid.value.copy(rgbToLinearVec(palette.mid, tmpMid));
    su.uSkyHoriz.value.copy(rgbToLinearVec(palette.hor, tmpHor));
    su.uSunUv.value.set(sunUvX, sunUvY);
    su.uMoonUv.value.set(moonUvX, moonUvY);
    su.uSunAlt.value = s.sunAltDeg;
    su.uSunVisible.value = sunOpacity;
    su.uMoonVisible.value = moonOpacity;
    su.uMoonIllum.value = s.moonFraction;
    su.uCloudCover.value = effectiveCloud;
    su.uNightFactor.value = nightFactor;
    su.uVisibilityFog.value = visFog;
    su.uDustFactor.value = dustFactor;
    su.uLightning.value = lightningStrength;
    su.uBright.value = palette.bright;

    // 2. Update Crisp Multi-Magnitude Starfield (spatial moonlight glare falloff)
    const starNightVis = 1.0 - smoothstep(-11.0, -2.5, s.sunAltDeg);
    const cloudStarMask = clamp(1.0 - (effectiveCloud / 78.0), 0, 1);
    const globalMoonContrast = moonActive ? lerp(1.0, 0.74, s.moonFraction) : 1.0;

    starsPoints.visible = starNightVis > 0.01 && cloudStarMask > 0.01;
    if (starsPoints.visible) {
        const stu = starsPoints.material.uniforms;
        stu.uTime.value = animTime;
        stu.uNightVisibility.value = starNightVis * 0.96;
        stu.uCloudMask.value = cloudStarMask;
        stu.uMoonIllum.value = s.moonFraction;
        stu.uGlobalMoonContrast.value = globalMoonContrast;
        stu.uMoonUv.value.set(moonUvX, moonUvY);
        stu.uMoonExcludeActive.value = moonActive ? 1.0 : 0.0;
    }

    // 3. Update 3D Sun
    sunGroup.visible = sunActive;
    if (sunActive) {
        const sw = uvToWorld(sunUvX, sunUvY);
        sunGroup.position.set(sw.x, sw.y, 0);
        sunMesh.material.uniforms.uTime.value = animTime;
        sunMesh.material.uniforms.uWarmth.value = sunWarmth;
        sunMesh.material.uniforms.uCloudCover.value = effectiveCloud;
        sunMesh.material.uniforms.uOpacity.value = sunOpacity;

        sunCoronaMesh.material.uniforms.uTime.value = animTime;
        sunCoronaMesh.material.uniforms.uWarmth.value = sunWarmth;
        sunCoronaMesh.material.uniforms.uCloudCover.value = effectiveCloud;
        sunCoronaMesh.material.uniforms.uOpacity.value = sunOpacity;
    }

    // 4. Update 3D Moon + Real-Time Astronomical Phase Light
    moonGroup.visible = moonActive;
    if (moonActive) {
        const mw = uvToWorld(moonUvX, moonUvY);
        moonGroup.position.set(mw.x, mw.y, 0);

        // Ultra-subtle organic lunar libration micro-drift
        moonMesh.rotation.y = -Math.PI * 0.5 + Math.sin(animTime * 0.06) * 0.035;
        moonMesh.rotation.x = Math.cos(animTime * 0.045) * 0.022;
        moonMesh.material.opacity = moonOpacity;

        // Position DirectionalLight strictly by real astronomical phase angle
        const phi = s.moonPhase * Math.PI * 2;
        const lx0 = Math.sin(phi);
        const lz0 = -Math.cos(phi);
        const tilt = clamp((s.moonAngle - s.parallacticAngle) * 0.5, -0.45, 0.45);
        const lx = lx0 * Math.cos(tilt);
        const ly = lx0 * Math.sin(tilt) + 0.04;
        const lz = lz0;
        const len = Math.hypot(lx, ly, lz) || 1;
        moonSunLight.position.set(
            mw.x + (lx / len) * 20,
            mw.y + (ly / len) * 20,
            (lz / len) * 20
        );
        moonSunLight.intensity = 3.2 * moonOpacity;
        moonEarthLight.intensity = 0.11 * moonOpacity;
        moonAmbientLight.intensity = 0.045 * moonOpacity;

        const mhu = moonHaloMesh.material.uniforms;
        mhu.uOpacity.value = moonOpacity;
        mhu.uIllum.value = s.moonFraction;
        mhu.uCloudScatter.value = clamp(effectiveCloud / 100, 0, 1);
    }

    // 5. Strict Zero-Cloud Gate (< 15% and wmo=0): clear skies skip the cloud shader completely
    const isTrulyClear = effectiveCloud < 15 && s.weatherCode === 0;
    const hasVolumetricClouds = !isTrulyClear && (effectiveCloud >= 15 || s.weatherCode === 2 || s.weatherCode === 3 || palette.isRain || palette.isStorm);
    const isWispyTier = false;
    const needCloudLayer = hasVolumetricClouds || visFog > 0.01 || dustFactor > 0.01;
    cloudMesh.visible = needCloudLayer;
    if (needCloudLayer) {
        let cLow = s.cloudLow / 100;
        let cMid = s.cloudMid / 100;
        let cHigh = s.cloudHigh / 100;
        // Synthesize structural low/mid billowing decks when API reports only high overcast (e.g. low=0, high=100)
        if (hasVolumetricClouds) {
            const tot = effectiveCloud / 100;
            cLow = Math.min(0.86, Math.max(cLow, tot * 0.62));
            cMid = Math.min(0.88, Math.max(cMid, tot * 0.78));
            cHigh = Math.min(0.82, Math.max(cHigh, tot * 0.55));
        } else {
            cLow = 0;
            cMid = 0;
            cHigh = 0;
        }

        const useSunLight = s.sunAltDeg > -4;
        const lightUvX = useSunLight ? sunUvX : (moonActive ? moonUvX : 0.5);
        const lightUvY = useSunLight ? sunUvY : (moonActive ? moonUvY : 0.85);
        const lightStrength = useSunLight
            ? smoothstep(-4, 6, s.sunAltDeg) * (1 - clamp(effectiveCloud / 160, 0, 0.45))
            : (moonActive ? (0.50 + 0.50 * s.moonFraction) : 0.10);

        const lightRgb = useSunLight
            ? lerpRgb([255, 245, 220], [255, 168, 92], sunWarmth)
            : (moonActive ? [196, 218, 250] : [96, 122, 168]);

        // Strictly separate Daytime, Golden Hour/Sunset, and Nighttime cloud palettes
        const dayWeight = smoothstep(4.0, 11.0, s.sunAltDeg);
        const nightWeight = 1.0 - smoothstep(-7.0, -2.0, s.sunAltDeg);
        const goldenWeight = clamp(1.0 - dayWeight - nightWeight, 0.0, 1.0);

        const overcastFrac = clamp((effectiveCloud - 55) / 45, 0, 1);
        const dayLit = palette.isStorm
            ? [155, 168, 186]
            : lerpRgb([255, 255, 255], [244, 247, 251], overcastFrac);
        const dayShd = palette.isStorm
            ? [52, 64, 84]
            : (palette.isRain
                ? [136, 152, 174]
                : lerpRgb([186, 202, 224], [174, 190, 212], clamp((effectiveCloud - 50) / 50, 0, 1)));

        const goldLit = lerpRgb([255, 212, 163], [255, 158, 107], sunWarmth);
        const goldShd = [122, 130, 158];

        const nightLit = [74, 98, 138];
        const nightShd = [16, 26, 46];

        const litTinted = [
            dayLit[0] * dayWeight + goldLit[0] * goldenWeight + nightLit[0] * nightWeight,
            dayLit[1] * dayWeight + goldLit[1] * goldenWeight + nightLit[1] * nightWeight,
            dayLit[2] * dayWeight + goldLit[2] * goldenWeight + nightLit[2] * nightWeight
        ];
        const shdBase = [
            dayShd[0] * dayWeight + goldShd[0] * goldenWeight + nightShd[0] * nightWeight,
            dayShd[1] * dayWeight + goldShd[1] * goldenWeight + nightShd[1] * nightWeight,
            dayShd[2] * dayWeight + goldShd[2] * goldenWeight + nightShd[2] * nightWeight
        ];

        const wispyOpacity = isWispyTier
            ? lerp(0.10, 0.18, clamp((effectiveCloud - 5) / 10, 0, 1))
            : 0.0;

        const cu = cloudMesh.material.uniforms;
        cu.uTime.value = animTime;
        cu.uWind.value = s.windSpeed;
        cu.uLightUv.value.set(lightUvX, lightUvY);
        cu.uLightStrength.value = lightStrength;
        cu.uLightColor.value.copy(rgbToLinearVec(lightRgb, tmpLightCol));
        cu.uCloudLit.value.copy(rgbToLinearVec(litTinted, tmpLit));
        cu.uCloudShadow.value.copy(rgbToLinearVec(shdBase, tmpShadow));
        cu.uCoverLow.value = cLow;
        cu.uCoverMid.value = cMid;
        cu.uCoverHigh.value = cHigh;
        cu.uCoverTotal.value = effectiveCloud / 100;
        cu.uWispyMode.value = isWispyTier ? 1.0 : 0.0;
        cu.uWispyOpacity.value = wispyOpacity;
        cu.uVisibilityFog.value = visFog;
        cu.uDustFactor.value = dustFactor;
        cu.uStormFactor.value = palette.isStorm ? 1.0 : (palette.isRain ? 0.5 : 0.0);
        cu.uLightning.value = lightningStrength;
        cu.uBright.value = palette.bright;
        cu.uNightFactor.value = nightFactor;
        cu.uMoonIllum.value = moonActive ? s.moonFraction : 0.0;

        // 5B. Foreground translucent cloud veil drifting ACROSS Sun or 3D Moon (>= 25% effective cover)
        if (foregroundCloudMesh) {
            const showFgVeil = (effectiveCloud >= 25 || palette.isRain || palette.isStorm) && (sunActive || moonActive);
            foregroundCloudMesh.visible = showFgVeil;
            if (showFgVeil) {
                const targetIsSun = sunActive && nightFactor < 0.5;
                const fgu = foregroundCloudMesh.material.uniforms;
                fgu.uTime.value = animTime;
                fgu.uWind.value = s.windSpeed;
                fgu.uTargetUv.value.set(targetIsSun ? sunUvX : moonUvX, targetIsSun ? sunUvY : moonUvY);
                fgu.uTargetStrength.value = targetIsSun ? sunOpacity : (moonActive ? s.moonFraction : 0.0);
                fgu.uNightFactor.value = nightFactor;
                fgu.uCloudFactor.value = clamp(effectiveCloud / 100, 0.25, 1.0);
                fgu.uCloudLit.value.copy(tmpLit);
                fgu.uCloudShadow.value.copy(tmpShadow);
                fgu.uLightColor.value.copy(tmpLightCol);
            }
        }
    } else if (foregroundCloudMesh) {
        foregroundCloudMesh.visible = false;
    }

    // 6. GPU Weather Particles
    rainLines.visible = palette.isRain || palette.isStorm;
    if (rainLines.visible) {
        const heavy = palette.isStorm || s.weatherCode === 65 || s.weatherCode === 82;
        const ru = rainLines.material.uniforms;
        ru.uTime.value = animTime;
        ru.uSlant.value = 0.06 + clamp(s.windSpeed / 95, 0, 0.24);
        ru.uLength.value = heavy ? 0.062 : 0.042;
        ru.uIntensity.value = palette.bright > 0.4 ? (heavy ? 0.52 : 0.34) : (heavy ? 0.58 : 0.40);
    }

    dustPoints.visible = dustFactor > 0.05;
    if (dustPoints.visible) {
        dustPoints.material.uniforms.uTime.value = animTime;
        dustPoints.material.uniforms.uOpacity.value = clamp(dustFactor * 0.42, 0.08, 0.36);
    }

    // Adaptive setTimeout cadence (zero 60Hz requestAnimationFrame VSync wakeups)
    if (palette.isRain || palette.isStorm) {
        currentFrameIntervalMs = FPS_STORM_INTERVAL_MS;
    } else if (cloudMesh.visible || dustPoints.visible) {
        currentFrameIntervalMs = FPS_CLOUD_INTERVAL_MS;
    } else {
        currentFrameIntervalMs = FPS_CLEAR_INTERVAL_MS;
    }

    try {
        renderer.render(scene, camera);
    } catch (err) {
        if (switchToCanvas2DFallback(err)) {
            renderCanvas2D(0.033, nowMs);
        }
        return;
    }

    // 7. Emit Theme + Dynamic Celestial Light Telemetry for Apple Weather HUD
    emitSceneTelemetry(s, palette, sunScreen, moonScreen, moonActive, sunWarmth, nowMs);
}

function scheduleNextTick() {
    stopLoop();
    if (isPaused || contextLost) return;
    renderTimerId = setTimeout(tick, currentFrameIntervalMs);
}

function tick() {
    renderTimerId = null;
    if (isPaused || contextLost) return;

    const nowMs = performance.now();
    const dtSec = lastFrameTs === 0
        ? 0.033
        : Math.min(10.0, Math.max(0.016, (nowMs - lastFrameTs) / 1000));
    lastFrameTs = nowMs;

    updateAndRender(dtSec, nowMs);
    scheduleNextTick();
}

function renderNowAndReschedule() {
    if (!initialized) initThree();
    forceTelemetry = true;
    const nowMs = performance.now();
    const dtSec = lastFrameTs === 0
        ? 0.033
        : Math.min(10.0, Math.max(0.016, (nowMs - lastFrameTs) / 1000));
    lastFrameTs = nowMs;
    updateAndRender(dtSec, nowMs);
    if (!isPaused) scheduleNextTick();
}

function startLoop() {
    if (isPaused || contextLost) return;
    renderNowAndReschedule();
}

function stopLoop() {
    if (renderTimerId !== null) {
        clearTimeout(renderTimerId);
        renderTimerId = null;
    }
}

function renderOnce() {
    if (!initialized) initThree();
    forceTelemetry = true;
    lastFrameTs = performance.now();
    updateAndRender(0.033, lastFrameTs);
}

const SkyEngine = {
    updateState(newState) {
        state = Object.assign({}, state, newState || {});
        forceTelemetry = true;
        if (initialized) {
            renderNowAndReschedule();
        }
    },
    setPaused(paused) {
        isPaused = !!paused;
        if (isPaused) {
            stopLoop();
        } else {
            forceTelemetry = true;
            startLoop();
        }
    },
    start(onSceneUpdate) {
        onSceneUpdateCb = onSceneUpdate;
        initThree();
        if (!isPaused) {
            startLoop();
        } else {
            renderOnce();
        }
    },
    renderOnce,
    getBackend: () => renderBackend
};

window.SkyEngine = SkyEngine;
export default SkyEngine;
