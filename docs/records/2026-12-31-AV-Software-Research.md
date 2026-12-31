# AV workstation software research

Reviewed 2026-12-31 against the managed, external and commercial awareness manifests and vendor source files. This is a candidate list for catalog review. No installer, package ID, signer, release baseline or deployment permission has been approved by this research.

## First review

| Candidate | Why add it | Suggested treatment and evidence |
| --- | --- | --- |
| MediaInfo | Quickly inspect codecs, frame rate, chroma, bit depth and audio tracks in client media. Complements VLC. | Utility awareness first. Windows GUI and CLI, open source. Review the exact package and installer before considering managed deployment. [MediaArea](https://mediaarea.net/en/MediaInfo) |
| Bitfocus Companion | Cross-vendor control surface for Stream Deck and virtual buttons, useful in commissioning and live production. | Role-specific awareness. Free/open source, Windows available. Review web administration and network exposure before any managed proposal. [Bitfocus](https://bitfocus.io/companion) |
| Yamaha R Remote | Configure R-series I/O preamps and firmware without a console. | P1 for Yamaha/Dante field roles. Vendor page, manual hold; firmware and Dante compatibility matter. [Yamaha](https://europe.yamaha.com/en/business/audio/products/software-apps/r-remote/) |
| Allen & Heath dLive Director | Offline show editing and online control of dLive systems. | P1 for live sound roles. Vendor-page awareness, project-pinned to system firmware. Firmware updates can affect live equipment. [Allen & Heath brochure](https://www.allen-heath.com/content/uploads/2023/05/AH-dLive-Brochure-19-AP11271_2-Web.pdf) and [update guidance](https://www.allen-heath.com/content/uploads/2023/10/dLive-firmware-update-instructions-Issue-6.2.pdf) |
| Allen & Heath Avantis Director | Offline show preparation and online control for Avantis. | P2 vendor-page awareness, separate from dLive. Match console firmware and show compatibility. [Allen & Heath](https://www.allen-heath.com/director-takes-centre-stage-in-avantis-firmware-v1-1/) |
| Yamaha DM7 Editor | Offline patch and scene preparation and online console operation. | P2 vendor-page awareness for DM7 roles. Windows support documented; match project and firmware. [Yamaha](https://in.yamaha.com/en/business/audio/products/software-apps/dm7-editor/) |
| Yamaha RIVAGE PM Editor | Prepare and operate RIVAGE PM systems from a computer. | P2 vendor-page awareness for installed or touring RIVAGE systems. Check engine and editor compatibility. [Yamaha manual](https://manual.yamaha.com/pa/mixers/RIVAGE_PM_series/en-US/5353386123.html) |
| Allen & Heath SQ MixPad | Windows editor/control for SQ consoles, including offline show work. | P2 vendor-page awareness. Match app and firmware major/minor as directed by the vendor; preserve offline shows across upgrades. [SQ resources](https://www.allen-heath.com/hardware/sq/sq-5/resources/) and [release notes](https://support.allen-heath.com/hc/en-gb/articles/43757630905361-SQ-Firmware-Release-Notes) |
| VB-CABLE | Virtual audio path between Windows applications for routing tests. | Optional utility awareness. Installs an audio driver, requires administrator installation and vendor documents reboot. Review licensing and driver signing before considering deployment. [VB-Audio](https://vb-audio.com/Cable/) |

## Specialized follow-up

| Candidate | Use and boundary | Evidence |
| --- | --- | --- |
| PTP Track Hound v2 | PTP traffic analysis for timing-sensitive AV networks. Awareness only. Free tier requires registration, paid tiers add active functions, and service installation is optional. Review capture visibility, service and listener impact. | [Meinberg user guide](https://www.ptptrackhound.com/download/ptptrackhound_v2_user_guide.pdf) |
| AMWA NMOS API Testing Tool | IPMX / broadcast interoperability testing for NMOS APIs. Lab-only awareness. Tests can announce mock mDNS services; isolate from production. Review Python dependencies and web service exposure. | [AMWA testing guide](https://specs.amwa.tv/nmos-testing/) |
| TSDuck | MPEG transport-stream inspection and analysis for broadcast or IPTV. CLI with active stream capabilities; optional role-specific utility. Windows installers and portable builds are documented. | [TSDuck](https://tsduck.io/) and [Windows binaries](https://tsduck.io/tsduck-binaries/) |
| FFmpeg / ffprobe | Inspect and process media and streams from the command line. Treat as a tool suite, with a reviewed Windows build source and build-specific license and codec review. Avoid unreviewed redistribution. | [ffprobe](https://ffmpeg.org/ffprobe.html), [build sources](https://ffmpeg.org/download.html), [licensing](https://ffmpeg.org/legal.html) |
| Monitor Asset Manager | Read and decode EDID and export display information. Useful alongside Extron EDID Manager for non-Extron displays. Older release; validate on supported Windows hardware before recommending installation. | [EnTech](https://entechtaiwan.com/util/moninfo.shtm) |
| Audio Precision APx500 | Precision audio testing for teams with APx analyzers or licensed Flex setups. Hardware/license-bound awareness, with version compatibility reviewed per instrument. | [Audio Precision](https://www.audioprecision.com/software) |
| USBPcap | USB request capture with Wireshark for difficult USB AV faults. Driver-bearing, opt-in lab use; verify current Windows signing and compatibility. Software capture cannot see every bus event. | [USBPcap](https://desowin.org/usbpcap/tour.html), [capture limits](https://desowin.org/usbpcap/capture_limitations.html) |
| Zoom Rooms / Teams Rooms diagnostics | Room endpoints and tenant portals are useful for support, but are not general workstation installers. Consider official support links and log-collection guidance as awareness only. | [Zoom Rooms](https://support.zoom.com/hc/en/article?id=zm_kb&sysparm_article=KB0057728), [Microsoft log collection](https://learn.microsoft.com/en-us/troubleshoot/microsoftteams/teams-rooms-and-devices/collect-device-logs) |

## Avoid duplicate entries

- Dante Updater and Dante Activator are installed with Dante Controller. Consider documenting the relationship on the existing record before adding independent detection. [Audinate](https://dev.audinate.com/GA/dante-controller/userguide/webhelp/content/about_dante_controller.htm)
- Wireshark, Nmap, PuTTY, Tera Term, USB Device Tree Viewer, Extron EDID Manager, REW, Open Sound Meter, Smaart and NDI Tools already have coverage in the current catalog. Check role and provider coverage before proposing another copy.
- Teams Rooms and Zoom Rooms software belongs on room endpoints. Keep room management and tenant access outside the workstation deployment worker.

## Review before implementation

1. Confirm product identity, supported Windows versions and architecture, official download access, licensing and any account or training requirements.
2. For vendor products, begin with `External` / `ManualHold` / `Hold` awareness records and official HTTPS links. Capture the firmware or project coupling and any driver, service, listener or firmware impact.
3. For a possible managed utility, independently verify the exact WinGet ID, source, publisher, installer behavior, risk and update policy. Run detection and compatibility checks on a representative Windows host. Keep uncertain facts unknown.
4. Compile vendor source changes with `build/Compile-CommercialCatalog.ps1` and validate with `-Check` when records are actually added. Research links alone do not establish live installer or physical-device acceptance.
