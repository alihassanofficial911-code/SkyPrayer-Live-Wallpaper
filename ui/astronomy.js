(function (global) {
    'use strict';

    const PI = Math.PI;
    const rad = PI / 180;
    const deg = 180 / PI;
    const dayMs = 1000 * 60 * 60 * 24;
    const J1970 = 2440588;
    const J2000 = 2451545;
    const obliquity = rad * 23.4397; // Obliquity of the Earth

    function toJulian(date) {
        return date.valueOf() / dayMs - 0.5 + J1970;
    }

    function toDays(date) {
        return toJulian(date) - J2000;
    }

    function rightAscension(l, b) {
        return Math.atan2(
            Math.sin(l) * Math.cos(obliquity) - Math.tan(b) * Math.sin(obliquity),
            Math.cos(l)
        );
    }

    function declination(l, b) {
        return Math.asin(
            Math.sin(b) * Math.cos(obliquity) + Math.cos(b) * Math.sin(obliquity) * Math.sin(l)
        );
    }

    function azimuth(H, phi, dec) {
        return Math.atan2(
            Math.sin(H),
            Math.cos(H) * Math.sin(phi) - Math.tan(dec) * Math.cos(phi)
        );
    }

    function altitude(H, phi, dec) {
        return Math.asin(
            Math.sin(phi) * Math.sin(dec) + Math.cos(phi) * Math.cos(dec) * Math.cos(H)
        );
    }

    function siderealTime(d, lw) {
        return rad * (280.16 + 360.9856235 * d) - lw;
    }

    function astroRefraction(h) {
        if (h < 0) h = 0;
        return 0.0002967 / Math.tan(h + 0.00312536 / (h + 0.08901179));
    }

    // Solar coordinates (SunCalc standard)
    function solarMeanAnomaly(d) {
        return rad * (357.5291 + 0.98560028 * d);
    }

    function eclipticLongitude(M) {
        const C = rad * (1.9148 * Math.sin(M) + 0.02 * Math.sin(2 * M) + 0.0003 * Math.sin(3 * M));
        const P = rad * 102.9372; // Perihelion of the Earth
        return M + C + P + PI;
    }

    function sunCoords(d) {
        const M = solarMeanAnomaly(d);
        const L = eclipticLongitude(M);
        return {
            dec: declination(L, 0),
            ra: rightAscension(L, 0)
        };
    }

    // Lunar geocentric ecliptic coordinates (SunCalc standard)
    function moonCoords(d) {
        const L = rad * (218.316 + 13.176396 * d); // Ecliptic longitude
        const M = rad * (134.963 + 13.064993 * d); // Mean anomaly
        const F = rad * (93.272 + 13.229350 * d);  // Mean distance

        const l = L + rad * 6.289 * Math.sin(M);
        const b = rad * 5.128 * Math.sin(F);
        const dt = 385001 - 20905 * Math.cos(M); // Distance to the moon in km

        return {
            ra: rightAscension(l, b),
            dec: declination(l, b),
            dist: dt
        };
    }

    /**
     * Returns Sun position for a given Date, latitude, and longitude.
     * azimuthDeg: 0 = North, 90 = East, 180 = South, 270 = West.
     */
    function getSunPosition(date, lat, lng) {
        const lw = rad * -lng;
        const phi = rad * lat;
        const d = toDays(date);
        const c = sunCoords(d);
        const H = siderealTime(d, lw) - c.ra;
        const alt = altitude(H, phi, c.dec);
        const az = azimuth(H, phi, c.dec); // 0 = South, + = West

        return {
            azimuth: az,
            altitude: alt,
            azimuthDeg: ((az * deg) + 180 + 360) % 360,
            altitudeDeg: alt * deg
        };
    }

    /**
     * Returns Moon position for a given Date, latitude, and longitude.
     * azimuthDeg: 0 = North, 90 = East, 180 = South, 270 = West.
     */
    function getMoonPosition(date, lat, lng) {
        const lw = rad * -lng;
        const phi = rad * lat;
        const d = toDays(date);
        const c = moonCoords(d);
        const H = siderealTime(d, lw) - c.ra;
        let h = altitude(H, phi, c.dec);

        // Formula 14.1 of "Astronomical Algorithms" 2nd edition by Jean Meeus (parallactic angle)
        const pa = Math.atan2(
            Math.sin(H),
            Math.tan(phi) * Math.cos(c.dec) - Math.sin(c.dec) * Math.cos(H)
        );

        // Altitude correction for atmospheric refraction
        h = h + astroRefraction(h);

        const az = azimuth(H, phi, c.dec);
        return {
            azimuth: az,
            altitude: h,
            azimuthDeg: ((az * deg) + 180 + 360) % 360,
            altitudeDeg: h * deg,
            distance: c.dist,
            parallacticAngle: pa
        };
    }

    /**
     * Returns Moon illumination fraction (0..1), phase (0..1), and bright-limb angle (rad).
     * phase: 0 = New Moon, 0.25 = First Quarter, 0.5 = Full Moon, 0.75 = Last Quarter.
     */
    function getMoonIllumination(date) {
        const d = toDays(date || new Date());
        const s = sunCoords(d);
        const m = moonCoords(d);
        const sdist = 149598000; // Distance from Earth to Sun in km

        const phi = Math.acos(
            Math.min(1, Math.max(-1,
                Math.sin(s.dec) * Math.sin(m.dec) +
                Math.cos(s.dec) * Math.cos(m.dec) * Math.cos(s.ra - m.ra)
            ))
        );
        const inc = Math.atan2(sdist * Math.sin(phi), m.dist - sdist * Math.cos(phi));
        const angle = Math.atan2(
            Math.cos(s.dec) * Math.sin(s.ra - m.ra),
            Math.sin(s.dec) * Math.cos(m.dec) -
            Math.cos(s.dec) * Math.sin(m.dec) * Math.cos(s.ra - m.ra)
        );

        const fraction = (1 + Math.cos(inc)) / 2;
        const phase = 0.5 + 0.5 * inc * (angle < 0 ? -1 : 1) / PI;

        return {
            fraction,
            phase,
            angle
        };
    }

    function getMoonPhaseName(phase, lang, fraction) {
        const isEn = lang === 'en';
        const frac = typeof fraction === 'number'
            ? fraction
            : (1 - Math.cos(phase * 2 * PI)) / 2;

        if (frac < 0.03) return isEn ? 'New Moon (No Moon)' : 'محاق (لا يوجد قمر)';
        if (frac < 0.45) {
            return phase < 0.5
                ? (isEn ? 'Crescent' : 'هلال')
                : (isEn ? 'Late Crescent' : 'هلال آخر الشهر');
        }
        if (frac <= 0.55) return isEn ? 'Half Moon' : 'نصف قمر';
        if (frac < 0.95) return isEn ? 'Nearly Full Moon' : 'قمر شبه مكتمل';
        return isEn ? 'Full Moon' : 'بدر مكتمل';
    }

    function formatMoonPhaseLabel(phase, fraction, lang) {
        const frac = typeof fraction === 'number'
            ? fraction
            : (1 - Math.cos(phase * 2 * PI)) / 2;
        const name = getMoonPhaseName(phase, lang, frac);
        if (frac < 0.03) return name;
        return `${name} • ${Math.round(frac * 100)}%`;
    }

    const Astronomy = {
        getSunPosition,
        getMoonPosition,
        getMoonIllumination,
        getMoonPhaseName,
        formatMoonPhaseLabel
    };

    if (typeof module !== 'undefined' && module.exports) {
        module.exports = Astronomy;
    }
    if (global) {
        global.Astronomy = Astronomy;
    }
})(typeof window !== 'undefined' ? window : globalThis);
