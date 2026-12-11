#!/usr/bin/env python3
"""Builds the website (GitHub Pages) into an output folder.

index.html and style.css are copied as they are. controls.html and server.html are made from
sections of README.md, so the controls and server instructions only need to be kept up to date
in one place. Needs pandoc.

Usage: python3 site/build.py <output folder>
"""
import os
import re
import shutil
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SITE = os.path.join(ROOT, "site")
REPO = "https://github.com/dark-inversion/Three-D-Velocity-Updated"


def section(readme, start, end):
    """The README text from the heading `start` up to (not including) the heading `end`."""
    i = readme.index("\n" + start + "\n")
    j = readme.index("\n" + end + "\n", i)
    return readme[i + 1:j]


def to_html(md):
    # Links to files in the repository point at GitHub; links to install steps point at the home page.
    md = re.sub(r"\]\(((?:TDV|linux|mac|release-notes)/[^)]*|LICENSE)\)", lambda m: "](%s/tree/master/%s)" % (REPO, m.group(1)), md)
    md = md.replace("](#mac)", "](index.html#mac)").replace("](#windows)", "](index.html#windows)").replace("](#linux)", "](index.html#linux)")
    html = subprocess.run(["pandoc", "-f", "gfm", "-t", "html5", "--no-highlight"],
                          input=md, capture_output=True, text=True, check=True).stdout
    return html.replace("<th>", '<th scope="col">')


def page(template, name, title, description, h1, body, out):
    head = template[:template.index('<main id="main">') + len('<main id="main">')]
    foot = template[template.index("</main>"):]
    head = re.sub(r"<title>[^<]*</title>", "<title>%s</title>" % title, head)
    head = re.sub(r'<meta name="description" content="[^"]*">', '<meta name="description" content="%s">' % description, head)
    head = head.replace(' aria-current="page"', "").replace('<a href="%s">' % name, '<a href="%s" aria-current="page">' % name)
    with open(os.path.join(out, name), "w", encoding="utf-8") as f:
        f.write(head + "\n<h1>%s</h1>\n" % h1 + body + foot)


def main():
    out = sys.argv[1]
    os.makedirs(out, exist_ok=True)
    for f in ("index.html", "style.css"):
        shutil.copy(os.path.join(SITE, f), out)
    with open(os.path.join(ROOT, "README.md"), encoding="utf-8") as f:
        readme = f.read()
    with open(os.path.join(SITE, "index.html"), encoding="utf-8") as f:
        template = f.read()

    controls = section(readme, "## Keyboard controls", "## Playing online")
    page(template, "controls.html", "Controls: Three-D Velocity",
         "Keyboard, gamepad and flight stick controls for Three-D Velocity, and its settings.",
         "Controls and settings", to_html(controls), out)

    server = section(readme, "## Hosting a server", "## Troubleshooting")
    server = server.split("\n", 1)[1].replace("\n### ", "\n## ")  # the page title replaces the section heading
    page(template, "server.html", "Hosting a server: Three-D Velocity",
         "How to run a Three-D Velocity multiplayer server on Linux or Windows.",
         "Hosting a server", to_html(server), out)
    print("Built the site in " + out)


if __name__ == "__main__":
    main()
