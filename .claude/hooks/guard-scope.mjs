// PreToolUse hook for Edit, Write and NotebookEdit: keeps a build session inside the paths its lead gave it.
//
// When .claude/session-scope.json exists in the working tree, an edit to a file in the tree is blocked (exit code 2)
// unless its path matches one of the file's allowed_paths globs. changelog.d/ is always allowed. Without the file,
// every edit is allowed. The file is gitignored: a lead writes it into each builder's worktree.
//
//   { "allowed_paths": ["src/Blazor.WhyDidYouRender/Tracking/**", "tests/Blazor.WhyDidYouRender.Tests/Tracking/*.cs"] }
//
// Globs are relative to the working tree, with forward slashes: ** matches across folders, * and ? within one, and a
// pattern ending in / matches everything under that folder. Files outside the working tree are blocked too (another
// checkout of the repo, say), except under the system temp folder and ~/.claude, where the scratchpad, plans and
// memory live. The scope file itself is never editable from a scoped session.

import { execFileSync } from "node:child_process";
import { existsSync, readFileSync } from "node:fs";
import { homedir, tmpdir } from "node:os";
import path from "node:path";

const input = JSON.parse(readFileSync(0, "utf8") || "{}");
const target = input?.tool_input?.file_path ?? input?.tool_input?.notebook_path;
if (!target) process.exit(0);

const cwd = input.cwd || process.cwd();
const root = workingTreeRoot(cwd);
const scopeFile = path.join(root, ".claude", "session-scope.json");
if (!existsSync(scopeFile)) process.exit(0);

const ignoreCase = process.platform === "win32";
const block = (reason) => {
	process.stderr.write(`Blocked by .claude/hooks/guard-scope.mjs: ${reason}\n`);
	process.exit(2);
};

let allowed;
try {
	allowed = JSON.parse(readFileSync(scopeFile, "utf8")).allowed_paths;
} catch (error) {
	block(`.claude/session-scope.json isn't valid JSON (${error.message}), so no edit can be checked against it. Ask your lead to fix it.`);
}
if (!Array.isArray(allowed)) {
	block(".claude/session-scope.json has no allowed_paths array. Ask your lead to fix it.");
}

const absolute = path.resolve(cwd, target);
const relative = toSlashes(path.relative(root, absolute));
const isInsideTree = relative !== "" && !relative.startsWith("../") && !path.isAbsolute(relative);

if (!isInsideTree) {
	const isScratch = [tmpdir(), path.join(homedir(), ".claude")].some((dir) => isUnder(absolute, dir));
	if (isScratch) process.exit(0);
	block(`${absolute} is outside this working tree (${root}), and this session is scoped to ${allowed.join(", ")}.`);
}

const matches = (pattern) => globToRegExp(pattern).test(relative);
const isScopeFile = equalPaths(relative, ".claude/session-scope.json");
if (!isScopeFile && (relative.startsWith("changelog.d/") || allowed.some(matches))) process.exit(0);

block(
	`${relative} is outside this session's scope (.claude/session-scope.json allows: ${allowed.join(", ") || "nothing"}, plus changelog.d/). ` +
		"If the fix really needs this file, stop and tell your lead instead of working around the scope.",
);

function workingTreeRoot(dir) {
	try {
		return path.resolve(execFileSync("git", ["rev-parse", "--show-toplevel"], { cwd: dir, encoding: "utf8" }).trim());
	} catch {
		return path.resolve(process.env.CLAUDE_PROJECT_DIR || dir);
	}
}

function toSlashes(p) {
	return p.split(path.sep).join("/");
}

function isUnder(file, dir) {
	const rel = path.relative(path.resolve(dir), file);
	return rel !== "" && !rel.startsWith("..") && !path.isAbsolute(rel);
}

function equalPaths(a, b) {
	return ignoreCase ? a.toLowerCase() === b.toLowerCase() : a === b;
}

function globToRegExp(glob) {
	let pattern = toSlashes(String(glob)).replace(/^\.\//, "");
	if (pattern.endsWith("/")) pattern += "**";
	let source = "";
	for (let i = 0; i < pattern.length; i++) {
		const c = pattern[i];
		if (c === "*" && pattern[i + 1] === "*") {
			const followedBySlash = pattern[i + 2] === "/";
			source += followedBySlash ? "(?:.*/)?" : ".*";
			i += followedBySlash ? 2 : 1;
		} else if (c === "*") {
			source += "[^/]*";
		} else if (c === "?") {
			source += "[^/]";
		} else {
			source += c.replace(/[.+^${}()|[\]\\]/g, "\\$&");
		}
	}
	return new RegExp(`^${source}$`, ignoreCase ? "i" : "");
}
