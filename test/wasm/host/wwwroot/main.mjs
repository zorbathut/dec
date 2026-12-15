// Node entry: run from the publish output's wwwroot. Main runs the suite and returns the failure count, which becomes the exit code; the report, ending in the DEC-TEST-EXIT sentinel, goes to stdout.
import { readdirSync } from 'node:fs';

// The publish fingerprints dotnet.js; the browser finds it through index.html's import map, which Node doesn't read.
const loaders = readdirSync(new URL('./_framework/', import.meta.url)).filter(name => /^dotnet(\.[a-z0-9]+)?\.js$/.test(name));
if (loaders.length !== 1) {
    console.error(`expected exactly one dotnet.js in _framework, found: ${loaders.join(', ') || 'none'}`);
    process.exit(1);
}
const { dotnet } = await import(`./_framework/${loaders[0]}`);
await dotnet.withApplicationArguments(...process.argv.slice(2)).runMainAndExit();
