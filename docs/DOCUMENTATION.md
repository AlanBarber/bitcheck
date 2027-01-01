# Documentation Site

The site uses MkDocs. Source pages are in `docs/`, and `mkdocs.yml` defines
the navigation and GitHub Pages URL.

## Preview and build locally

From the repository root, create a Python virtual environment, install the
documentation dependencies, and start the preview server:

```bash
python -m venv .venv
```

Activate it with `source .venv/bin/activate` on macOS/Linux or
`.venv\Scripts\Activate.ps1` in PowerShell on Windows, then run:

```bash
python -m pip install -r requirements-docs.txt
python -m mkdocs serve
```

Open the local URL printed by MkDocs. To validate links and build the site:

```bash
python -m mkdocs build --strict
```

The generated `site/` directory is ignored by Git.

## GitHub Pages

To publish manually, first check that the `gh-pages` branch is reserved for
this site: MkDocs updates that branch and pushes it to the `origin` remote.
From the repository root, run:

```bash
python -m mkdocs gh-deploy --strict
```

In the repository's **Settings > Pages**, select **Deploy from a branch**,
then choose `gh-pages` and `/ (root)`. Once Pages is enabled and a deployment
succeeds, the site is available at <https://alanbarber.github.io/bitcheck/>.
Re-run `gh-deploy` after changing the documentation to publish updates.
