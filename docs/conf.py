# Sphinx configuration for DicomStrictCompare's user documentation (release to-do RD11).
# Pages are MyST Markdown; build with the command in requirements.txt.
project = "DicomStrictCompare"
author = "crcrewso"
copyright = "DicomStrictCompare contributors"
release = "2.0.0"
version = "2.0"

extensions = ["myst_parser"]
myst_enable_extensions = ["colon_fence", "deflist"]
myst_heading_anchors = 3
source_suffix = {".md": "markdown"}
exclude_patterns = ["_build"]

html_theme = "sphinx_rtd_theme"
html_title = f"DicomStrictCompare {release}"

latex_documents = [("index", "DicomStrictCompare.tex", "DicomStrictCompare", author, "manual")]
