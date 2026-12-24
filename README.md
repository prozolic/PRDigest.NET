# PRDigest.NET

Displays AI-summarized information of Pull Requests merged in [dotnet/runtime](https://github.com/dotnet/runtime).
This is inspired by [YuheiNakasaka/rails-pr-digest](https://github.com/YuheiNakasaka/rails-pr-digest).

## How it Works

The application runs automatically via GitHub Actions every day at midnight (UTC). It:
1. Collects Pull Requests merged in the previous day from dotnet/runtime
2. Summarizes each PR using Claude API.
3. Generates markdown summaries and saves them to the archives directory
4. Converts all markdown files to HTML pages
5. Deploys the generated HTML to GitHub Pages

## AI Model

Claude Sonnet 5.6

### Previous models

- Claude Sonnet 5.5: used from October 9, 2026 to December 23, 2026
- Claude Haiku 4.5: used from December 21, 2025 to October 8, 2026

## Development

### System environment

- .NET 11
- C# 15

### Dependencies

- [markdig](https://github.com/xoofx/markdig)
- [octokit.net](https://github.com/octokit/octokit.net)
- [anthropic-sdk-csharp](https://github.com/anthropics/anthropic-sdk-csharp)

### Links

- [dotnet/runtime](https://github.com/dotnet/runtime)
- [Claude Docs - Models overview](https://platform.claude.com/docs/en/about-claude/models/overview)

## RSS Feed

https://prozolic.github.io/PRDigest.NET/feed.xml

## Third-party Notices

### C#

#### Markdig

- Version: 1.8.0
- URL: https://github.com/xoofx/markdig
- Copyright (c) 2018-2019, Alexandre Mutel
- Licensed under the [BSD 2-Clause License](https://github.com/xoofx/markdig/blob/main/license.txt)

#### Octokit\.NET

- Version: 14.0.0
- URL: https://github.com/octokit/octokit.net
- Copyright (c) 2017 GitHub, Inc.
- Licensed under the [MIT License](https://github.com/octokit/octokit.net/blob/main/LICENSE.txt)

#### Anthropic SDK for C\#

- Version: 13.25.0
- URL: https://github.com/anthropics/anthropic-sdk-csharp
- Copyright 2023 Anthropic, PBC.
- Licensed under the [MIT License](https://github.com/anthropics/anthropic-sdk-csharp/blob/main/LICENSE)

### HTML

#### Inter

- URL: https://github.com/rsms/inter
- Copyright (c) 2016 The Inter Project Authors
- Licensed under the [SIL Open Font License, Version 1.1](https://github.com/rsms/inter/blob/master/LICENSE.txt)

#### JetBrains Mono

- URL: https://github.com/JetBrains/JetBrainsMono
- Copyright 2020 The JetBrains Mono Project Authors
- Licensed under the [SIL Open Font License, Version 1.1](https://github.com/JetBrains/JetBrainsMono/blob/master/OFL.txt)

#### Prism

- Version: 1.29.0
- URL: https://github.com/PrismJS/prism
- Copyright (c) 2012 Lea Verou
- Licensed under the [MIT License](https://github.com/PrismJS/prism/blob/master/LICENSE)

#### Material Design Icons

- Icon: rss
- URL: https://pictogrammers.com/library/mdi/icon/rss/
- Copyright (c) 2014 Austin Andrews (https://templarian.com/)
- Licensed under the [Apache License, Version 2.0](https://github.com/Templarian/MaterialDesign/blob/master/LICENSE)

#### GitHub Octicons

- Icon: mark-github
- URL: https://github.com/primer/octicons/blob/main/icons/mark-github-24.svg
- Copyright (c) 2012 GitHub, Inc.
- Licensed under the [MIT License](https://github.com/primer/octicons/blob/main/LICENSE)
