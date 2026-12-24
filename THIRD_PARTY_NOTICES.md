# Third-party notices

The [MIT license](LICENSE) applies to original Delvionics code and documentation. It does not relicense the third-party materials listed below, code generated from CIG's protocol definitions, or dependencies. Their respective copyright notices and license terms remain in effect.

## Star Citizen protocol definitions and generated code

This product includes software developed by Cloud Imperium Games.

The unmodified `api.proto` and `types.proto` definitions in [src/MJCS.Delvionics.Game/Protocol](src/MJCS.Delvionics.Game/Protocol) originate from [cig-oss/sc-stardeck-plugin](https://github.com/cig-oss/sc-stardeck-plugin/tree/8e7c47f9f8834e31eb4363d9aff0d7fbd1ffc78b), revision `8e7c47f9f8834e31eb4363d9aff0d7fbd1ffc78b`. The build generates C# protocol and gRPC client code from these definitions. These materials remain subject to the **Star Citizen Developer Terms and Licence**, rather than Delvionics' MIT license.

- [Full CIG license](src/MJCS.Delvionics.Game/Protocol/LICENSE)
- [Original copyright and asset notices](src/MJCS.Delvionics.Game/Protocol/NOTICE)
- [Source provenance and description of Delvionics additions](src/MJCS.Delvionics.Game/Protocol/ORIGIN.txt)

CIG's terms restrict its materials and adaptations to Star Citizen and require the integrated tools, applications, documentation and features to remain free. Commercial use requires RSI's prior written agreement. Voluntary donations are allowed only under the conditions in section 2. This summary does not replace the full terms, including those governing game integrations, player data and security.

Delvionics adds its own adapter, telemetry presentation, local companion, tray UI and browser dashboard. It is independent, unofficial, and neither endorsed nor supported by RSI or Cloud Imperium Games. The protocol import includes no CIG game artwork, action icons, logos, fonts or plugin binary; those assets are not licensed by Delvionics' MIT license.

## Runtime dependencies

| Component | License | Included license or notices |
| --- | --- | --- |
| QRCoder | MIT; copyright Raffael Herrmann and Shane Krueger | [QRCoder license](src/MJCS.Delvionics.Companion/QRCoder-LICENSE.txt) |
| Tabler Icons (selected outline icon paths in the dashboard) | MIT; copyright Paweł Kuna | [Tabler Icons license](src/MJCS.Delvionics.Companion/Licenses/Tabler-Icons.txt) |
| Google.Protobuf | BSD 3-Clause; copyright Google Inc. | [Protocol Buffers license](src/MJCS.Delvionics.Companion/Licenses/Google.Protobuf.txt) |
| gRPC for .NET, including Grpc.Net.Client | Apache License 2.0 | [Apache License 2.0](src/MJCS.Delvionics.Companion/Licenses/Apache-2.0.txt) |
| Microsoft.Extensions.FileProviders.Embedded and .NET, ASP.NET Core and Windows Desktop components | MIT, with additional third-party notices for bundled components | [.NET license](src/MJCS.Delvionics.Companion/Licenses/DotNet.txt), [.NET third-party notices](src/MJCS.Delvionics.Companion/Licenses/DotNet-ThirdParty.txt), [ASP.NET Core third-party notices](src/MJCS.Delvionics.Companion/Licenses/AspNetCore-ThirdParty.txt) |

Self-contained Windows releases include the .NET runtimes; framework-dependent releases use the runtimes installed on the recipient's PC. The companion embeds the existing CIG and runtime license texts and notices and displays them under **Settings → Licences and notices**.

## Build and test dependencies

NuGet restores build and test tools separately, including Grpc.Tools, Microsoft.NET.Test.Sdk, xUnit, its Visual Studio runner and ZXing.Net. npm restores TypeScript (Apache-2.0), Node.js type definitions (MIT), and playwright-core (Apache-2.0) from [package-lock.json](package-lock.json). Playwright supports the optional browser check. These development tools are not shipped with the executable. They retain their own licenses and package notices; they are not relicensed under Delvionics' MIT license. See the package references in [src/MJCS.Delvionics.Game/MJCS.Delvionics.Game.csproj](src/MJCS.Delvionics.Game/MJCS.Delvionics.Game.csproj) and [test/MJCS.Delvionics.Tests/MJCS.Delvionics.Tests.csproj](test/MJCS.Delvionics.Tests/MJCS.Delvionics.Tests.csproj), and the browser-test instructions in [README.md](README.md).

## Redistribution

Preserve the applicable license texts, copyright notices and provenance when redistributing source or compiled releases. Include Delvionics' MIT license and these notices with your release materials as well as the third-party notices applicable to the components you distribute. MIT permissions for original Delvionics code do not override CIG's terms for the bundled Star Citizen integration.
