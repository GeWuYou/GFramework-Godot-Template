"""Unit tests for scripts/auto_tag.py."""
from __future__ import annotations

import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

SCRIPTS_DIR = Path(__file__).resolve().parents[1]
if str(SCRIPTS_DIR) not in sys.path:
    sys.path.insert(0, str(SCRIPTS_DIR))

import auto_tag


class FakeGitHubTagAPI:
    """In-memory mock of GitHubTagAPI for deterministic unit tests."""

    def __init__(self, initial_tags: dict[str, str] | None = None, *, race_commit: str | None = None) -> None:
        self.tags: dict[str, str] = dict(initial_tags or {})
        self.created_messages: dict[str, str] = {}
        self.calls: list[tuple[str, str, str]] = []
        self.race_commit = race_commit

    def tag_commit_sha(self, repository: str, tag: str) -> str | None:
        self.calls.append(("get", repository, tag))
        return self.tags.get(tag)

    def create_annotated_tag(self, repository: str, tag: str, commit_sha: str, message: str) -> bool:
        self.calls.append(("create", repository, tag))
        if self.race_commit is not None:
            self.tags[tag] = self.race_commit
            return False
        self.tags[tag] = commit_sha
        self.created_messages[tag] = message
        return True


def _git(repo: Path, *args: str) -> str:
    return subprocess.check_output(
        ["git", "-C", str(repo), *args],
        text=True,
        encoding="utf-8",
    ).strip()


def _init_repo(repo: Path, *, baseline_version: str = "0.1.0") -> None:
    _git(repo, "init", "-b", "main")
    _git(repo, "config", "user.name", "Test Author")
    _git(repo, "config", "user.email", "test@example.com")
    (repo / "VERSION").write_text(f"{baseline_version}\n", encoding="utf-8", newline="\n")


def _commit(repo: Path, filename: str, content: str, message: str) -> str:
    target = repo / filename
    target.parent.mkdir(parents=True, exist_ok=True)
    target.write_text(content, encoding="utf-8", newline="\n")
    _git(repo, "add", filename)
    _git(repo, "commit", "-m", message)
    return _git(repo, "rev-parse", "HEAD")


class AutoTagTests(unittest.TestCase):
    def test_skips_when_already_tagged_locally(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            repo = Path(tmp)
            _init_repo(repo)
            sha = _commit(repo, "README.md", "v1\n", "feat: initial release")
            _git(repo, "tag", "-a", "v1.0.0", "-m", "v1.0.0", sha)

            receipt = auto_tag.auto_tag(repo, revision=sha, dry_run=True)
            self.assertFalse(receipt["created"])
            self.assertEqual(receipt["status"], "already_tagged")
            self.assertEqual(receipt["tag"], "v1.0.0")
            self.assertEqual(receipt["revision"], sha)

    def test_skips_when_superseded_by_newer_tag(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            repo = Path(tmp)
            _init_repo(repo)
            first = _commit(repo, "a.txt", "1\n", "feat: first")
            second = _commit(repo, "b.txt", "2\n", "feat: second")
            _git(repo, "tag", "-a", "v1.0.0", "-m", "v1.0.0", second)

            receipt = auto_tag.auto_tag(repo, revision=first, dry_run=True)
            self.assertFalse(receipt["created"])
            self.assertEqual(receipt["status"], "superseded_by_newer_tag")
            self.assertEqual(receipt["tag"], "v1.0.0")

    def test_skips_non_releasable_commits(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            repo = Path(tmp)
            _init_repo(repo)
            base = _commit(repo, "a.txt", "1\n", "feat: initial")
            _git(repo, "tag", "-a", "v1.0.0", "-m", "v1.0.0", base)
            _commit(repo, "docs.md", "note\n", "docs: update readme")
            ci_sha = _commit(repo, "ci.yml", "ci\n", "ci(release): refine workflow")

            receipt = auto_tag.auto_tag(repo, revision=ci_sha, dry_run=True)
            self.assertFalse(receipt["created"])
            self.assertEqual(receipt["status"], "skipped_no_releasable_commits")
            self.assertIsNone(receipt["tag"])
            self.assertEqual(receipt["latest_tag"], "v1.0.0")

    def test_post_1_0_bumps_patch_minor_major(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            repo = Path(tmp)
            _init_repo(repo)
            base = _commit(repo, "a.txt", "1\n", "feat: initial")
            _git(repo, "tag", "-a", "v1.0.0", "-m", "v1.0.0", base)

            patch_sha = _commit(repo, "a.txt", "2\n", "fix: resolve edge case")
            patch = auto_tag.auto_tag(repo, revision=patch_sha, dry_run=True)
            self.assertEqual(patch["status"], "would_create")
            self.assertEqual(patch["tag"], "v1.0.1")
            self.assertEqual(patch["release_level"], "patch")

            minor_sha = _commit(repo, "b.txt", "3\n", "feat: add new helper")
            minor = auto_tag.auto_tag(repo, revision=minor_sha, dry_run=True)
            self.assertEqual(minor["tag"], "v1.1.0")
            self.assertEqual(minor["release_level"], "minor")

            major_sha = _commit(repo, "c.txt", "4\n", "feat!: redesign layout")
            major = auto_tag.auto_tag(repo, revision=major_sha, dry_run=True)
            self.assertEqual(major["tag"], "v2.0.0")
            self.assertEqual(major["release_level"], "major")

    def test_pre_1_0_stays_in_0_x_y_and_supports_promote(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            repo = Path(tmp)
            _init_repo(repo, baseline_version="0.1.0")
            first = _commit(repo, "a.txt", "1\n", "feat: bootstrap")
            seed = auto_tag.auto_tag(repo, revision=first, dry_run=True)
            self.assertEqual(seed["tag"], "v0.1.0")
            self.assertTrue(seed["prerelease"])
            _git(repo, "tag", "-a", "v0.1.0", "-m", "v0.1.0", first)

            breaking = _commit(repo, "b.txt", "2\n", "feat!: breaking pre-1.0 change")
            pre = auto_tag.auto_tag(repo, revision=breaking, dry_run=True)
            self.assertEqual(pre["tag"], "v0.2.0")
            self.assertTrue(pre["prerelease"])

            promoted = auto_tag.auto_tag(repo, revision=breaking, release_mode="promote_1_0_0", dry_run=True)
            self.assertEqual(promoted["tag"], "v1.0.0")
            self.assertFalse(promoted["prerelease"])

    def test_dry_run_does_not_call_api(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            repo = Path(tmp)
            _init_repo(repo)
            base = _commit(repo, "a.txt", "1\n", "feat: initial")
            _git(repo, "tag", "-a", "v1.0.0", "-m", "v1.0.0", base)
            head = _commit(repo, "b.txt", "2\n", "fix: small bug")
            api = FakeGitHubTagAPI()

            receipt = auto_tag.auto_tag(
                repo,
                api=api,  # type: ignore[arg-type]
                repository="owner/sample-repo",
                revision=head,
                dry_run=True,
            )
            self.assertEqual(receipt["status"], "would_create")
            self.assertEqual(api.calls, [])

    def test_creates_annotated_tag_and_handles_remote_idempotency_and_conflicts(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            repo = Path(tmp)
            _init_repo(repo)
            base = _commit(repo, "a.txt", "1\n", "feat: initial")
            _git(repo, "tag", "-a", "v1.0.0", "-m", "v1.0.0", base)
            head = _commit(repo, "b.txt", "2\n", "feat: add capability")

            api = FakeGitHubTagAPI()
            created = auto_tag.auto_tag(
                repo,
                api=api,  # type: ignore[arg-type]
                repository="owner/sample-repo",
                revision=head,
            )
            self.assertTrue(created["created"])
            self.assertEqual(created["status"], "created")
            self.assertEqual(created["tag"], "v1.1.0")
            self.assertEqual(api.tags["v1.1.0"], head)
            header, _, payload_text = api.created_messages["v1.1.0"].partition("\n\n")
            self.assertEqual(header, "v1.1.0")
            payload = json.loads(payload_text)
            self.assertEqual(payload["revision"], head)
            self.assertEqual(payload["tag"], "v1.1.0")

            # Repeating against the same remote SHA is idempotent.
            repeat = auto_tag.auto_tag(
                repo,
                api=api,  # type: ignore[arg-type]
                repository="owner/sample-repo",
                revision=head,
            )
            self.assertFalse(repeat["created"])
            self.assertEqual(repeat["status"], "already_tagged_remote")

            # A remote tag pointing at a different SHA must be rejected.
            conflict_api = FakeGitHubTagAPI({"v1.1.0": base})
            with self.assertRaises(auto_tag.AutoTagError):
                auto_tag.auto_tag(
                    repo,
                    api=conflict_api,  # type: ignore[arg-type]
                    repository="owner/sample-repo",
                    revision=head,
                )

            # HTTP 422 race recovery succeeds when remote matches target SHA, fails on mismatch.
            race_ok = FakeGitHubTagAPI(race_commit=head)
            recovered = auto_tag.auto_tag(
                repo,
                api=race_ok,  # type: ignore[arg-type]
                repository="owner/sample-repo",
                revision=head,
            )
            self.assertFalse(recovered["created"])
            self.assertEqual(recovered["status"], "already_tagged_remote")

            race_bad = FakeGitHubTagAPI(race_commit=base)
            with self.assertRaises(auto_tag.AutoTagError):
                auto_tag.auto_tag(
                    repo,
                    api=race_bad,  # type: ignore[arg-type]
                    repository="owner/sample-repo",
                    revision=head,
                )

    def test_writes_github_output_and_summary(self) -> None:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            repo = root / "repo"
            repo.mkdir()
            _init_repo(repo)
            base = _commit(repo, "a.txt", "1\n", "feat: initial")
            _git(repo, "tag", "-a", "v1.0.0", "-m", "v1.0.0", base)
            head = _commit(repo, "b.txt", "2\n", "fix: patch issue")

            gh_out = root / "github_output.txt"
            summary = root / "summary.md"
            rc = auto_tag.main([
                "--root", str(repo),
                "--revision", head,
                "--dry-run",
                "--github-output", str(gh_out),
                "--summary-file", str(summary),
            ])
            self.assertEqual(rc, 0)
            output_text = gh_out.read_text(encoding="utf-8")
            self.assertIn("created=false\n", output_text)
            self.assertIn("status=would_create\n", output_text)
            self.assertIn("tag=v1.0.1\n", output_text)
            self.assertIn("latest_tag=v1.0.0\n", output_text)
            summary_text = summary.read_text(encoding="utf-8")
            self.assertIn("Auto Tag Result: `would_create`", summary_text)
            self.assertIn("`v1.0.1`", summary_text)


if __name__ == "__main__":
    unittest.main()
