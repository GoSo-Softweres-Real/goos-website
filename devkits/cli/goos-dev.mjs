#!/usr/bin/env node
// GoOS Dev Kit CLI - scaffold and validate GoOS app/game packages
import { cpSync, existsSync, mkdirSync, readFileSync, writeFileSync, readdirSync, statSync } from "node:fs";
import { dirname, join, resolve, relative } from "node:path";
import { fileURLToPath } from "node:url";

const here = dirname(fileURLToPath(import.meta.url));
const kit = resolve(here, "..");
const [cmd, ...args] = process.argv.slice(2);

function usage() {
  console.log("GoOS Dev Kit CLI\n\n  node goos-dev.mjs create <app|game> <folder>\n  node goos-dev.mjs validate <folder>\n");
}

function create(type, dest) {
  if (type !== "app" && type !== "game") { console.error("Type must be 'app' or 'game'."); process.exit(1); }
  if (!dest) { console.error("Missing destination folder."); process.exit(1); }
  const target = resolve(dest);
  const template = join(kit, "templates", type);
  mkdirSync(target, { recursive: true });
  cpSync(template, target, { recursive: true });
  // copy SDK next to entry
  const sdk = join(kit, "goos-sdk.js");
  if (existsSync(sdk)) cpSync(sdk, join(target, "goos-sdk.js"));
  // give the package a unique id from the folder name
  const slug = target.split(/[\\/]/).pop().toLowerCase().replace(/[^a-z0-9_.-]/g, "-");
  const manifestPath = join(target, "manifest.json");
  const m = JSON.parse(readFileSync(manifestPath, "utf8"));
  m.id = "com.goso." + slug;
  writeFileSync(manifestPath, JSON.stringify(m, null, 2));
  console.log("Created " + type + " package at " + target);
  console.log("Next: edit manifest.json + index.html, then copy the folder to the USB and install it from GoOS -> Apps -> GoOS Dev Kit.");
}

function validate(dir) {
  if (!dir) { console.error("Missing package folder."); process.exit(1); }
  const target = resolve(dir);
  const errors = [];
  const manifestPath = join(target, "manifest.json");
  if (!existsSync(manifestPath)) { console.error("manifest.json not found in " + target); process.exit(1); }
  let m;
  try { m = JSON.parse(readFileSync(manifestPath, "utf8")); } catch (e) { console.error("manifest.json is not valid JSON: " + e.message); process.exit(1); }
  for (const k of ["id", "name", "type", "entry"]) if (!m[k]) errors.push("Missing manifest field: " + k);
  if (m.type && m.type !== "app" && m.type !== "game") errors.push("type must be 'app' or 'game'");
  if (m.id && !/^[A-Za-z0-9_.-]{2,64}$/.test(m.id)) errors.push("id must be 2-64 chars of A-Z a-z 0-9 _ . -");
  if (m.entry && !existsSync(join(target, m.entry))) errors.push("Entry file not found: " + m.entry);
  if (m.icon && [...String(m.icon)].length > 4) errors.push("icon should be a single emoji");
  if (errors.length === 0) {
    const files = readdirSync(target);
    console.log("OK: " + m.name + " [" + m.type + "] v" + (m.version || "1.0.0") + " - " + files.length + " files in " + relative(process.cwd(), target));
  } else {
    console.error("Invalid package:\n - " + errors.join("\n - "));
    process.exit(2);
  }
}

if (!cmd || cmd === "help" || cmd === "--help") usage();
else if (cmd === "create") create(args[0], args[1]);
else if (cmd === "validate") validate(args[0]);
else { usage(); process.exit(1); }
