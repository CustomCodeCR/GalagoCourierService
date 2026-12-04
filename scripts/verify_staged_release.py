"""Fail closed: only an explicitly authorized, identical staged tree may deploy."""
import json
import os
import subprocess
import urllib.request
from pathlib import Path

def verify(meta, tree, event, manual, fetch):
    if meta.get("productionPromotionAuthorized") is not True:
        raise ValueError("Release has no explicit production authorization")
    if event not in ("push", "workflow_dispatch"):
        raise ValueError("Unsupported production event")
    if event == "workflow_dispatch" and manual != "true":
        raise ValueError("Manual production approval is required")
    runs = fetch("/actions/workflows/deploy-staging.yml/runs?branch=develop&event=push&status=success&per_page=50")["workflow_runs"]
    for run in runs:
        if run.get("head_branch") != "develop" or run.get("event") != "push" or run.get("conclusion") != "success":
            continue
        sha = run["head_sha"]
        if fetch("/git/commits/" + sha)["tree"]["sha"] != tree:
            continue
        jobs = fetch("/actions/runs/" + str(run["id"]) + "/jobs?filter=latest&per_page=100")["jobs"]
        if all(any(j["name"] == n and j["conclusion"] == "success" for j in jobs) for n in ("validate", "build", "deploy")):
            return run["id"], sha
    raise ValueError("No successful develop deployment with identical tree and all required jobs")

def main():
    if os.environ["GITHUB_REPOSITORY"] != "CustomCodeCR/GalagoCourierService" or os.environ["GITHUB_REF"] != "refs/heads/master":
        raise ValueError("Production requires the Courier master branch")
    token = os.environ["GH_TOKEN"]
    if not token:
        raise ValueError("Missing read-only GitHub token")
    base = os.environ.get("GITHUB_API_URL", "https://api.github.com") + "/repos/" + os.environ["GITHUB_REPOSITORY"]
    def fetch(path):
        req = urllib.request.Request(base + path, headers={"Authorization": "Bearer " + token, "Accept": "application/vnd.github+json", "User-Agent": "courier-release-gate"})
        with urllib.request.urlopen(req, timeout=15) as response:
            return json.load(response)
    meta = json.loads(Path("version.json").read_text())
    if meta.get("component") != "GalagoCourierService":
        raise ValueError("Unexpected component")
    tree = subprocess.check_output(["git", "rev-parse", "HEAD^{tree}"], text=True).strip()
    run, sha = verify(meta, tree, os.environ["GITHUB_EVENT_NAME"], os.environ.get("MANUAL_APPROVED", ""), fetch)
    print(f"Authorized production release {meta['releaseId']}; identical staged tree {tree}, run {run}, SHA {sha}")

if __name__ == "__main__":
    main()
