// PreToolUse hook for Bash: blocks commands that publish, release, merge or rewrite shared history.
// Publishing and releases are the maintainer's calls, and merging goes through auto-merge (see CLAUDE.md, "Never publish"
// and "Who merges"). Exit code 2 blocks the call and shows stderr to Claude.
//
// Blocked: dotnet nuget push, git tag (listing tags is fine), gh release create, gh pr merge, and git push with
// --force, -f or a +refspec unless it uses --force-with-lease. git merge is fine: branches catch up with main by
// merging it in.

import { readFileSync } from "node:fs";

const input = JSON.parse(readFileSync(0, "utf8") || "{}");
const command = String(input?.tool_input?.command ?? "");

// Splitting on shell separators keeps one command's flags from counting against the next. Commands nested in
// quotes (bash -c "...") still match, because the patterns look at words, not at the start of a segment.
const segments = command.split(/&&|\|\||[;|\n]/);
const git = String.raw`\bgit(?:\s+-[cC]\s+(?:"[^"]*"|'[^']*'|\S+))*\s+`;

const rules = [
	{
		test: (s) => /\bdotnet\s+nuget\s+push\b/.test(s),
		reason: "`dotnet nuget push` publishes to a NuGet feed. Releases are the maintainer's call; publish.yml does it from a GitHub release.",
	},
	{
		test: (s) => {
			const match = new RegExp(`${git}tag\\b(.*)$`).exec(s);
			if (!match) return false;
			const args = words(match[1]);
			const isListing =
				args.length === 0 ||
				args.some((a) => ["-l", "--list", "--contains", "--no-contains", "--points-at", "--merged", "--no-merged"].includes(a));
			return !isListing;
		},
		reason: "`git tag` creates or deletes a tag, and a pushed v* tag is a release. Releases are the maintainer's call. (Listing tags with `git tag -l` is fine.)",
	},
	{
		test: (s) => /\bgh\s+release\s+create\b/.test(s),
		reason: "`gh release create` triggers publish.yml, which pushes to nuget.org for good. Releases are the maintainer's call.",
	},
	{
		test: (s) => /\bgh\s+pr\s+merge\b/.test(s),
		reason: "Agents never run `gh pr merge`. The maintainer merges held pull requests; the rest go through the app's auto-merge tool after review (see CLAUDE.md, 'Who merges').",
	},
	{
		test: (s) => {
			const match = new RegExp(`${git}push\\b(.*)$`).exec(s);
			if (!match) return false;
			const args = words(match[1]);
			const usesLease = args.some((a) => a.startsWith("--force-with-lease"));
			const forces = args.some(
				(a) => a === "--force" || /^-[A-Za-z]*f[A-Za-z]*$/.test(a) || (a.startsWith("+") && a.length > 1),
			);
			return forces && !usesLease;
		},
		reason: "This `git push` forces without `--force-with-lease`, which can throw away commits someone else pushed. Use `git push --force-with-lease`, or merge main in instead of rebasing.",
	},
];

for (const segment of segments) {
	const broken = rules.find((rule) => rule.test(segment));
	if (broken) {
		process.stderr.write(`Blocked by .claude/hooks/guard-bash.mjs: ${broken.reason}\n`);
		process.exit(2);
	}
}
process.exit(0);

// Quotes come off each word, so `bash -c "git push --force"` reads --force, not --force".
function words(text) {
	return text
		.trim()
		.split(/\s+/)
		.map((word) => word.replace(/^["']+|["']+$/g, ""))
		.filter(Boolean);
}
