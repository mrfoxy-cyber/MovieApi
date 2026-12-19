// Run with node --test tools/Themes.test.mjs
import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';

const read = path => readFileSync(new URL('../' + path, import.meta.url), 'utf8');
const theme = path => read('Shared.Blazor.Themes/wwwroot/' + path);
const names = css => new Set([...css.matchAll(/(--[\w-]+)\s*:/g)].map(match => match[1]));
const dark = names(theme('colors/dark.css'));
const light = names(theme('colors/light.css'));

test('Both palettes define the same colors', () => {
    assert.deepEqual(light, dark);
    for (const name of ['--canvas', '--surface', '--text', '--accent', '--on-accent'])
        assert.ok(dark.has(name), name);
});

test('Host, templates and controls can resolve their CSS variables', () => {
    const shared = new Set([...dark, ...names(theme('foundations.css'))]);
    const files = ['MovieApi.Blazor/wwwroot/app.css', 'Shared.Blazor.Themes/wwwroot/base.css'];
    for (const root of ['MovieApi.Blazor/Components', 'MovieApi.Blazor.Controls', 'MovieApi.Blazor.Presentation',
        'Shared.Blazor.Components/Common']) {
        const paths = readdirSync(new URL('../' + root, import.meta.url), { recursive: true });
        for (const path of paths) {
            const relative = path.replaceAll('\\', '/');
            if (relative.endsWith('.razor.css') && !/^(bin|obj)\//.test(relative))
                files.push(root + '/' + relative);
        }
    }

    for (const path of files) {
        const css = read(path);
        const local = names(css);
        // The poster component supplies a movie-specific hue on its element.
        if (path.endsWith('/MoviePoster.razor.css')) local.add('--hue');
        for (const [, name] of css.matchAll(/var\(\s*(--[\w-]+)/g))
            assert.ok(shared.has(name) || local.has(name), path + ' uses an unknown variable ' + name);
    }
});
