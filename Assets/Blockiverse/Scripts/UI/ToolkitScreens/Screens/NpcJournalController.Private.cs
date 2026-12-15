#if UNITY_EDITOR || (DEBUG && BLOCKIVERSE_PRIVATE_DIALOGUE)
using System;
using System.Collections;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Blockiverse.Core;
using Blockiverse.Npc;
using UnityEngine;
using UnityEngine.Networking;

namespace Blockiverse.UI
{
    // A tester invite is scoped to the optional relay. It is never a provider key.
    // No player information, world data, microphone, prompts or free text on this path.
    [Serializable]
    public sealed class NpcStoryInvite
    {
        public string endpoint;
        public string invite;
        public bool Valid => Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) &&
            uri.Scheme == Uri.UriSchemeHttps && string.IsNullOrEmpty(uri.UserInfo) &&
            uri.AbsolutePath == "/v1/story" && uri.Fragment == "" && uri.Query == "" &&
            !string.IsNullOrEmpty(invite) && Regex.IsMatch(invite, @"\Abv_[a-zA-Z0-9_-]{32,64}\z");
    }

    [Serializable]
    public sealed class NpcStoryReply
    {
        public string line;
        public string emotion;
        public bool Valid => !string.IsNullOrWhiteSpace(line) && line.Length <= 124 &&
            emotion is "warm" or "thoughtful" or "amused" &&
            Regex.IsMatch(line, @"\A[A-Za-z][A-Za-z ,’'—-]*[A-Za-z’'][.!?…]\z");
    }

    public sealed partial class NpcJournalController
    {
        UnityWebRequest pendingStory;
        Coroutine storyReader;
        NpcStoryInvite invitation;
        bool offered;

        static NpcStoryInvite ReadInvitation()
        {
#if BLOCKIVERSE_PRIVATE_DIALOGUE
            if (!Debug.isDebugBuild) return null;
            try
            {
                var file = new FileInfo(Path.Combine(BlockiversePlayerStorage.Root, "story-invite.json"));
                if (!file.Exists || file.Length > 1024) return null;
                var config = JsonUtility.FromJson<NpcStoryInvite>(File.ReadAllText(file.FullName));
                if (config?.Valid == true) return config;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
#endif
            return null;
        }

        partial void CancelStory()
        {
            if (storyReader != null) StopCoroutine(storyReader);
            storyReader = null;
            pendingStory?.Abort();
            pendingStory?.Dispose();
            pendingStory = null;
            invitation = null;
            offered = false;
        }

        partial void OfferStory(int actor, NpcGuide.Bio person)
        {
            if (!LiveAdult() || pendingStory != null) return;
            invitation ??= ReadInvitation();
            if (invitation == null) return;
            if (!offered)
            {
                Choice(options, "Online story", () =>
                {
                    offered = true;
                    line = "Ask for a short AI story? The private service receives this character’s ID and your invite code.";
                });
                return;
            }
            Choice(options, "Ask once", () =>
            {
                if (!LiveAdult() || Nearby((NpcKind)index).Id != actor || pendingStory != null) return;
                offered = false;
                line = "Listening…";
                storyReader = StartCoroutine(Story(actor, person));
            });
            Choice(options, "Cancel", () => { offered = false; line = null; });
        }

        IEnumerator Story(int actor, NpcGuide.Bio person)
        {
            // Give the click handler a chance to finish before showing a reply.
            yield return null;
            if (!LiveAdult() || invitation == null || Nearby((NpcKind)index).Id != actor)
            {
                storyReader = null;
                line = null;
                Invalidate();
                yield break;
            }
            var message = Encoding.UTF8.GetBytes("{\"character\":\"" + person.id + "\"}");
            var request = new UnityWebRequest(invitation.endpoint, "POST",
                new DownloadHandlerBuffer(), new UploadHandlerRaw(message)) { timeout = 3, redirectLimit = 0 };
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("Authorization", "Bearer " + invitation.invite);
            pendingStory = request;
            var operation = request.SendWebRequest();
            double deadline = Time.realtimeSinceStartupAsDouble + 3;
            while (!operation.isDone && request.downloadedBytes <= 1024 &&
                Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            string answer = person.quote;
            if (request.result == UnityWebRequest.Result.Success && request.downloadedBytes <= 1024)
            {
                try
                {
                    var result = JsonUtility.FromJson<NpcStoryReply>(request.downloadHandler.text);
                    if (result?.Valid == true) answer = result.line;
                }
                catch (ArgumentException) { /* The authored line is always available. */ }
            }
            storyReader = null;
            CancelStory();
            line = LiveAdult() && Nearby((NpcKind)index).Id == actor ? answer : null;
            Invalidate();
        }
    }
}
#endif
