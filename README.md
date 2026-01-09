# Google Remote Desktop Hide Indicator

A Windows utility to hide the indicator dialog in Google Chrome Remote Desktop by patching the `remoting_core.dll` resource. This tool is intended for advanced users who want to remove the always-on indicator for privacy or aesthetic reasons.

## What Does It Hide?
This tool hides the Chrome Remote Desktop indicator overlay shown below:

![Chrome Remote Desktop Indicator](example/chrome_remote_desktop_indicator.jpg)

## Features
- Detects Chrome Remote Desktop installation
- Stops the chromoting service and kills related processes
- Patches the indicator dialog in `remoting_core.dll` for all languages
- Restores original file permissions after patching
- Requires administrator privileges

## Usage
1. **Download the latest release** from the [Releases](https://github.com/224Abhay/Google-Remote-Desktop-Hide-Indicator/releases) page.
2. The tool will automatically detect and patch Chrome Remote Desktop if installed.

## Build Instructions
- Requires [.NET 10.0 SDK](https://dotnet.microsoft.com/) and Windows.
- Clone the repository:
  ```sh
  git clone https://github.com/224Abhay/Google-Remote-Desktop-Hide-Indicator.git
  cd Google-Remote-Desktop-Hide-Indicator
  ```
- Build and publish:
  ```sh
  dotnet publish -c Release -r win-x64 --self-contained true
  ```
- The EXE will be in `bin/Release/net10.0-windows/win-x64/publish/`.

## Disclaimer

This project is an independent, community-created utility and is **not affiliated with, endorsed by, or supported by Google LLC**.

Google Chrome Remote Desktop and related components are trademarks or registered trademarks of Google LLC. All trademarks belong to their respective owners.

This tool modifies locally installed files on the user’s system. By using this software, you acknowledge that you are solely responsible for any consequences, including potential violations of software license agreements, system instability, or loss of functionality.

Users are responsible for ensuring that their use of this tool complies with applicable laws, regulations, and software license agreements.

This software is provided **“as is”**, without warranty of any kind, express or implied. The authors accept **no liability** for any damages or issues arising from the use of this software.

This project is intended for educational and experimental purposes to demonstrate Windows resource patching techniques.


## License
This project is licensed under the terms of the MIT License. See the [LICENSE](LICENSE) file for details.
