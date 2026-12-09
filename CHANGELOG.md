# Changelog

What changed in each release of Armaria, newest first.

<!--
Each release has a section headed "## <version>", optionally followed by " - <date>"
(e.g. "## 1.2.0 - 2027-03-01"). The release workflow publishes the text under the heading
that matches <Version> in src/Directory.Build.props as that release's notes, and won't
release a version that has no section here: write it in the commit that bumps the version.
-->

## 1.0.0-rc.2 - 2026-12-09

The second release candidate for 1.0.0.

- The server checks GitHub once a day for a newer release of Armaria and tells admins in
  **Settings → About**. Setting `ARMARIA_UPDATE_CHECK` to `off` turns the check off.

## 1.0.0-rc.1 - 2026-12-09

The first release candidate for 1.0.0.
