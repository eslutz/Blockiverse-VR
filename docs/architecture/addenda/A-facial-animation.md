# Blockiverse architecture plan — Addendum A

**Facial animation and lip sync** · Revised December 29, 2026

This addendum governs live avatar expression in Sections 5–7 of the *Blockiverse architecture plan*. Addendum K governs the separate permission to transmit speech. A player can use either feature, both or neither.

## What other players see

Treat facial movement as part of the player's live avatar pose. Apply movement locally without waiting for the network. In multiplayer, share only compact permitted values such as mouth shapes, called visemes, or jaw opening. The avatar stream never carries microphone samples, encoded speech or a recording.

Offer the same optional lip sync in single-player, LAN and private dedicated sessions. Solo analysis stays on the device. On a LAN, the other headset may see the player's mouth move but receives no speech from Blockiverse. Only an eligible private dedicated session can carry speech through Addendum K. Continue to support external conversations, including Quest party chat. Blockiverse never joins those calls or provides text chat.

## One animation choice, separate voice controls

**Facial animation and lip sync** defaults to **Automatic**. The other value is **Disabled**. This setting governs local expression and sharing with eligible viewers for native and Meta avatars. Microphone Access reports device permission and availability. Voice Chat is a separate opt-in. Respect an existing Disabled choice when introducing voice.

Before requesting system permission, explain the purposes supported by the installed build. In a voice-capable build, use wording such as the following.

> Blockiverse can use your microphone to move your avatar’s mouth. Other players may see it move even when you mute your voice. On a supported private server, you can separately choose to send speech through that server to other players. Allowing microphone access alone never turns on voice chat.

| Player decision | Animation behavior | Voice behavior |
| --- | --- | --- |
| Allow microphone access for Automatic | Use one permitted local provider and share eligible movement. | Voice stays off unless separately enabled. |
| Deny or revoke operating-system microphone permission | If animation requested or used the microphone, save Disabled and clear local and remote expressions. No provider may bypass a refusal. | Stop capture and turn Voice Chat off. Restoring permission alone cannot start transmission. |
| Decline the animation prompt or select Disabled | Stop facial motion locally and remotely. Keep head, hand and body motion. | Leave separately authorized speech unchanged. Never animate the face from received voice as a workaround. |
| Mute Microphone or turn Voice Chat off | Keep Automatic available. Another person may still see movement. | Mute stops sending. Turning Voice Chat off also stops listening. |
| Disable Microphone in the game | Release capture and clear audio-driven mouth motion. Independently permitted hardware tracking can run only under Automatic. | Stop all outgoing speech. Eligible listening can continue. Re-enabling capture does not resume a previous transmission. |

Remember animation preferences per player on that device across launches, worlds and avatar changes. After an explicit opt-out, require the player to choose Automatic again. If permission is still blocked, explain how to restore it. Avoid repeated prompts. Treat the animation explanation and permission decision as applying to animation alone. Where a system grant already exists for another purpose or profile, present the equivalent choice before first use for animation.

Players can still see other eligible avatars’ expressions without providing their own. Use the system prompt where available. If the platform provides no prompt, ask the player directly before using the microphone. A host cannot activate a guest’s microphone. Apply platform and account restrictions independently to capture, expression sharing and speech.

## How Automatic selects a source

Choose one source for mouth movement at a time. Use Addendum K’s shared capture service for microphone samples. Prefer a supported avatar or runtime API that can use that input or supply expressions without competing for the device. If it cannot coexist with voice, fall back to a permitted local analyzer or a resting face. Select by what the running client can actually use, independently of which avatar the player wears.

| Preference | Source | What it provides |
| --- | --- | --- |
| 1 | Hardware facial tracking through the device runtime | Actual facial motion, including silent expressions, without needing microphone input. |
| 2 | Platform speech animation, such as Meta Audio to Expressions | The runtime estimates expression or mouth shape from speech. Prefer the derived values when the runtime supplies them directly. |
| 3 | Portable, on-device speech analysis in Unity | Estimate visemes, the mouth shapes associated with speech sounds, from permitted local microphone input. |
| 4 | Local microphone level | Drive a simple jaw opening when richer analysis is unavailable. This requires the same microphone access as other audio analysis. |
| 5 | Resting face | Preserve a natural idle appearance without suggesting that the player is speaking. |

Include the platform entitlements needed by each supported client. Request access only to inputs the active source needs. A headset that tracks facial movement directly can use Automatic without opening the microphone. Respect the platform’s facial tracking permissions and any previous opt-out.

**Distinguish a refusal from an interruption.** Revoking an input permission used for animation sets the animation preference to Disabled. A busy microphone, silent stream, tracking interruption, or suspended app leaves Automatic selected. Clear stale facial motion locally and remotely, let the face rest, and resume when a permitted source becomes available. Never take the microphone away from an external call.

## Platform boundaries

**Quest 3 and 3S.** Prefer [Meta Movement SDK Audio to Expressions](https://developers.meta.com/vr/documentation/unity/move-face-tracking/) for either avatar appearance. These devices derive lip movement from audio. [Microphone permission](https://developers.meta.com/vr/documentation/native/android/move-face-tracking/) is required even when the game receives only expression values. Meta’s [Mic Switcher](https://developers.meta.com/vr/documentation/unity/ps-mic-switcher/) can assign the microphone to party chat, and [Horizon OS can silence input](https://developers.meta.com/vr/essentials/horizon-os-audio/) while another service is listening.

**The external call takes priority.** Respect the microphone route selected on the headset. Whether Meta continues to supply valid expressions while party chat owns the microphone is unverified. Check this on Quest 3 and 3S before relying on it. When the party call prevents animation, keep the call uninterrupted and the setting on Automatic. On loss of microphone routing, stop outgoing voice and clear its queued samples. Never use a second recorder to bypass the player’s choice.

**Steam Frame and PC VR.** In standalone mode, Frame uses only inputs available to the on-headset client. In streamed mode, the Steam Machine or other PC running Blockiverse owns the single animation source. Use headset tracking or a microphone only when the PC runtime exposes it. Treat streamed input loss separately from leaving the world. Apply the same capability checks to other PC VR headsets.

**Desktop and handheld.** Windows, macOS, Linux, and SteamOS clients can animate their own avatars when suitable input is available. Displaying another player's facial motion on Steam Deck or any desktop requires no local capture hardware, microphone permission, or VR runtime.

## Shared motion and project ownership

Consider a Quest player using a Meta avatar while talking to a friend on Discord. An eligible Quest viewer can see the Meta appearance. A Steam Deck viewer sees the same player's saved native appearance. When the player shares facial motion, both renderers can express the same mouth movement at the level of detail their rigs support. Neither viewer needs access to the call.

| Project area from Section 7 of the architecture plan | Responsibility |
| --- | --- |
| `Client`, `UI`, and device adapters | Own the player choice, determine eligibility, request access, and select a provider. Keep platform APIs and local microphone processing on the client. |
| `Player` | Describe optional, short-lived facial motion alongside head and hand pose. Keep the description independent of rig names, vendor data formats, and call membership. |
| `Avatars` and `MetaAvatars` | Give native faces a common set of mouth shapes from the outset. Map movement to the chosen appearance. Apply the same setting to [Meta avatar tracking and streams](https://developers.meta.com/vr/documentation/unity/meta-avatars-ovravatarentity/) so embedded expressions cannot bypass Disabled. |
| `Networking` and `Server` | Carry permitted expression values as transient motion. An eligible dedicated server can separately relay encoded speech under Addendum K. It performs no capture, speech decoding, mixing or avatar rendering. Missing animation updates leave gameplay unchanged. |

## Audio and expression data

Analyze speech for mouth motion locally and discard samples as soon as each permitted consumer finishes. Never analyze incoming call audio or mixed system playback. Keep expressions out of saves, player profiles, logs and analytics. An animation failure leaves gameplay, the network session and independently authorized voice available.

Smooth remote motion independently of voice delivery. When updates end, settle to rest. Mouth movement can reveal that a player is speaking even while muted. Show actual voice transmission separately. A moving avatar cannot establish who can hear the player.

## Effect on existing project guidance

The Quest [manifest](https://github.com/eslutz/Blockiverse-VR/blob/main/Assets/Plugins/Android/AndroidManifest.xml) and [build validation](https://github.com/eslutz/Blockiverse-VR/blob/main/Assets/Blockiverse/Scripts/Editor/AndroidApkValidation.cs) need a scoped microphone exception in ordinary builds shipping these features. Keep packages without a microphone use free of the permission. Verify the signed build, explanations and disclosures together. Preserve the private NPC pilot's separate packaging, consent and data path.

On Quest 3 and 3S, test denial, interruption, party routing, animation without speech and speech with animation off. Check both the native and Meta streams for stale or embedded expressions after opt-out. The implementation agent chooses provider APIs, rig mapping and compact pose representation within these boundaries.
