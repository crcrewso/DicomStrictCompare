# Sphinx configuration for DicomStrictCompare's user documentation (release to-do RD11).
# Pages are MyST Markdown; build with the command in requirements.txt.
project = "DicomStrictCompare"
author = "crcrewso"
copyright = "DicomStrictCompare contributors"
release = "2.0.0"
version = "2.0"

extensions = ["myst_parser"]
myst_enable_extensions = ["colon_fence", "deflist", "dollarmath"]
myst_heading_anchors = 3
source_suffix = {".md": "markdown"}
exclude_patterns = ["_build"]

html_theme = "sphinx_rtd_theme"
html_title = f"DicomStrictCompare {release}"

# Formulas as MathML, which browsers draw themselves: Sphinx's default loads MathJax from the internet, and the window's
# Help works offline. docutils does the conversion.
html_math_renderer = "mathml"


def _formula(block):
    def visit(translator, node):
        from docutils import nodes
        from docutils.utils.math.latex2mathml import tex2mathml

        formula = tex2mathml(node.astext(), as_block=block)
        translator.body.append(f'<div class="formula">{formula}</div>' if block else formula)
        raise nodes.SkipNode

    return visit


def setup(app):
    app.add_html_math_renderer("mathml", (_formula(False), None), (_formula(True), None))
    app.add_css_file("formulas.css")


html_static_path = ["_static"]

latex_documents = [("index", "DicomStrictCompare.tex", "DicomStrictCompare", author, "manual")]
