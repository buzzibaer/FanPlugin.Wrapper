# FanPlugin.Wrapper

[![Latest release](https://img.shields.io/github/v/release/buzzibaer/FanPlugin.Wrapper)](https://github.com/buzzibaer/FanPlugin.Wrapper/releases/latest)
![Windows](https://img.shields.io/badge/platform-Windows-blue)
![.NET Framework](https://img.shields.io/badge/.NET_Framework-4.7.2-purple)

Use a holographic fan as a video topper for a virtual pinball cabinet. I built this so that loading a Visual Pinball table starts its matching video. PuP-Pack and ROM events can switch clips during play, too.

**[Download the standalone tester](https://github.com/buzzibaer/FanPlugin.Test/releases/latest)** · **[Download the wrapper DLL](https://github.com/buzzibaer/FanPlugin.Wrapper/releases/latest)** · **[Get PupScript](pupscript/pupscript_js.pup)**

Watch: [Table startup](https://youtu.be/gSEaMVhVHcs) · [Cabinet demo](https://youtu.be/rK_Xfbv4QXQ) · [ROM and PuP events](https://youtu.be/YnqAcIEPP1M)

## Quick start: test your fan first

You need Windows, .NET Framework 4.7.2 or later, and a video already on the fan's SD card. The tester includes its own DLL and runs without COM registration or pinball software.

1. Download the [tester ZIP](https://github.com/buzzibaer/FanPlugin.Test/releases/latest), extract all files together and run `FanPlugin.Test.exe`.
2. Connect the PC to the fan's Wi-Fi. Windows may show **No Internet**. Close the phone app during testing.
3. Choose a [protocol tab](#choosing-a-protocol). Start with its default settings. Request the file list if available.
4. Enter a known video ID and click **Play Video** or **Set Video on Fan**. Check that the fan actually switches to the expected clip.
5. Note the working tab, IP address, port and ID. Use those settings when you [install the wrapper](#installation).

![FanPlugin.Test 1.4.0 with the FanHttp tab selected, default port 80 and video ID 5](docmedia/standalone-tester.png)

## Choosing a protocol

All four implementations default to `192.168.4.1`. The PupScript selector chooses the protocol. Changing a port alone cannot switch protocols, even when two fans look identical.

| Tester tab | `FAN_HARDWARE_VERSION` | Default connection | What ID `5` does |
|---|---:|---|---|
| Fan V2 (`Fan`) | `2` (default) | TCP 5233 | Sends numeric ID `05` using V2 commands |
| Fan V3 (`FanV3`) | `3` | TCP 5233 | Sends device index `05` using V3 commands |
| Fan20320 | `20320` | TCP 20320 | Looks up `000005.bin` and sends its position in the device's list |
| FanHttp | `80` | HTTP 80 | Requests `000005.bin` by name |

- **Fan V2 and V3:** Use **Get File List From Fan** and check the ID on your device. Both support single and loop playback modes.
- **Fan20320:** Click **Play Video**. The wrapper fetches the list automatically and caches it for the TCP session. Reconnect after changing the SD card contents.
- **FanHttp:** Try **Get File List**, then **Get Playback Status** for a snapshot of the current playback. If the list includes `000005.bin`, try **Play Video** with ID `5`.

> **Hardware status:** A Missyou MS4 owner [confirmed](https://github.com/buzzibaer/FanPlugin.Wrapper/issues/2#issuecomment-8266364134) that FanHttp at `192.168.4.1:80` could list files, read playback status and switch videos with six-digit `.bin` filenames in Tester 1.4.0. PupScript on that cabinet is still unverified. `FanV3` and `Fan20320` have not been verified on physical hardware.

## Configuring the fan to static IP

If the cabinet loses internet access when it joins the fan's Wi-Fi, the fan may be supplying a second default gateway. You can give the **PC's dedicated fan adapter** a static IPv4 address and keep internet traffic on Ethernet or another Wi-Fi adapter.

```mermaid
flowchart LR
    Router[Home router] ---|Ethernet| PC[Pinball cabinet]
    PC --- USB[Dedicated USB Wi-Fi adapter]
    USB ---|Wi-Fi| Fan[Holographic fan]
```

Press **Win + R**, run `ncpa.cpl`, right-click the fan's Wi-Fi adapter and open **Properties → Internet Protocol Version 4 (TCP/IPv4) → Properties**. For a fan at `192.168.4.1`, use these example settings:

| PC adapter setting | Value |
|---|---|
| IP address | `192.168.4.2` if available |
| Subnet mask | `255.255.255.0` (prefix length `24`) |
| Default gateway | Leave blank |
| DNS servers | Leave blank |

Keep the tester's **Server IP** set to the fan's address (`192.168.4.1`). If your home network also uses `192.168.4.0/24`, resolve the overlap before testing. Keep an open fan network isolated from your home LAN and turn off network sharing on that adapter.

<details>
<summary>Show Windows IPv4 settings (German interface)</summary>

![Windows IPv4 properties showing 192.168.4.2, subnet mask 255.255.255.0 and an empty default gateway](docmedia/network-static-ip.png)

</details>

## Preparing the SD card

Use the manufacturer's software to prepare compatible media. The wrapper only selects existing files; it does not convert or upload videos.

Use IDs **0–99** in PupScript. For Fan20320 and FanHttp, name files with six digits, including leading zeros, followed by `.bin`: `000003.bin`, `000005.bin`, `000006.bin`. Pass `5` for `000005.bin`. For V2 and V3, confirm the device's numeric mapping in the tester before assigning events.

Starting with Wrapper 0.5.2, FanHttp checks that the exact filename is in the device's file list before sending a playback request. A name such as `05anglerfish.bin` does not match ID `5`. To test that file without renaming it, use **Play Selected File** in Tester 1.6.0 or later.

<details>
<summary>Show example filenames on the original SD card</summary>

![Windows Explorer showing six-digit video filenames on the fan's SD card](docmedia/sd-card-structure.png)

</details>

## Installation

### Register the DLL

Save [FanPlugin.Wrapper.dll](https://github.com/buzzibaer/FanPlugin.Wrapper/releases/latest) in a permanent folder such as `C:\FanPlugin`. Open **Command Prompt as administrator** and run the command matching the process that hosts PupScript. A 32-bit host needs 32-bit registration even on 64-bit Windows.

**32-bit host**

```bat
"%WINDIR%\Microsoft.NET\Framework\v4.0.30319\RegAsm.exe" "C:\FanPlugin\FanPlugin.Wrapper.dll" /codebase
```

**64-bit host**

```bat
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\RegAsm.exe" "C:\FanPlugin\FanPlugin.Wrapper.dll" /codebase
```

Adjust the DLL path if needed. `/codebase` records that location, so keep the DLL there.

### Install and configure PupScript

Save the raw [pupscript_js.pup](pupscript/pupscript_js.pup) file in the root of your table's PuP-Pack. Back up any existing script first. Edit the settings at the top to match the working tester tab. For example, for **FanHttp**:

```js
var FAN_HARDWARE_VERSION = 80; // 2 = V2, 3 = V3, 20320 = Fan20320, 80 = FanHttp
var FAN_SERVER_IP_OVERRIDE = "";
var FAN_SERVER_PORT_OVERRIDE = 0;
var FAN_CONNECT_TIMEOUT_OVERRIDE = 0;
var FAN_SOCKET_TIMEOUT_OVERRIDE = 0;
```

The supplied script defaults to `2`. Empty IP and zero overrides preserve the selected class's defaults, including **3000 ms** each for connection and socket timeouts. If you changed the port in the tester, set `FAN_SERVER_PORT_OVERRIDE` separately.

### Map table startup and ROM events

Edit the existing functions in the script. `CreateFan()` reuses the selected COM object. The example starts video `3` and selects single-video mode only on V2 and V3.

```js
function StartUp() {
    var fan = CreateFan();
    if (FAN_HARDWARE_VERSION == 2 || FAN_HARDWARE_VERSION == 3) {
        fan.selectSingleVideoPlaybackMode();
    }
    fan.playVideoWithId(3);
}
```

In **PuP-Pack Editor → Triggers**, find the event for your table. In this example, **ballsaved** uses `D7`: type `D`, index `7`.

![PuP-Pack Editor trigger list with D7 highlighted for ballsaved](docmedia/puppack-trigger.png)

When `D7` becomes active, play video `5`. The supplied script also maps `D0` to video `6`. Keep any other mappings your table needs.

```js
function GetEvent(eType, eIndex, eValue) {
    if (eType == "D" && eIndex == 7 && eValue == 1) {
        CreateFan().playVideoWithId(5);
    }
    if (eType == "D" && eIndex == 0 && eValue == 1) {
        CreateFan().playVideoWithId(6);
    }
}
```

See [NailBuster's PuP capture guide](https://www.nailbuster.com/wikipinup/doku.php?id=pup_capture) for more about table events.

## Upgrading

1. Close applications using the wrapper and back up your DLL and customized scripts.
2. Replace the DLL in its permanent folder and [register it again](#register-the-dll).
3. Merge your hardware settings and event mappings into the updated script for each table. Older scripts that create `FanPlugin.Wrapper.Fan` directly always select V2.
4. Restart the host and verify both table startup and a known event.

## Troubleshooting

| Symptom | What to check |
|---|---|
| Windows won't join the fan's Wi-Fi | Verify the network name and adapter. Try connecting manually before changing wrapper settings. |
| Ping works but the connection is refused | Ping only confirms IP reachability. Verify the protocol tab and port, then close any other controller and retry. |
| Connection times out | Check the fan's IP, Wi-Fi connection and overlapping network ranges. |
| ActiveX cannot create the object | Check the installed DLL version, registration path and host architecture. |
| Wrong clip or file missing | Check the [ID mapping](#choosing-a-protocol), leading zeros and SD card contents. Restart the tester to refresh a cached list. |
| HTTP command rejected | Check the file list and playback status separately. Record the exact action and log message. |
| Internet stops working | Check the [fan adapter's default gateway](#configuring-the-fan-to-static-ip). |

For a [support request](https://github.com/buzzibaer/FanPlugin.Wrapper/issues), include the fan model, manufacturer app, Windows and tester versions, tab, endpoint, action and exact log message. Mention whether the manufacturer's app works and what the fan actually displayed. Redact personal filenames and device identifiers.

## Original hardware

![Original two-blade holographic fan used in the cabinet](docmedia/install5.png)

The original product listing is no longer available. Similar-looking fans can use different controllers. The [original manufacturer's software page](https://huangbanjin.gitee.io/bergerh/) is included for reference.
