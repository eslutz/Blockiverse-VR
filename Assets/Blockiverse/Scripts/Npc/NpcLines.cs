using System;

namespace Blockiverse.Npc
{
    // Stable script text lets the PC recording tool key each reading to the
    // speaker and exact words. The second journal line can contain live counts.
    // Recordings are keyed by a hash of the exact text: never edit a line here
    // without re-recording it, and keep moved lines byte-identical.
    public static partial class NpcLines
    {
        // Clara and Della both say this when the three-way courtship is not ready.
        public const string AllThreeReady = "Only if all three of us are ready.";

        // Kate, accepting an expedition. Its length is NpcSimulation.ExpeditionTicks.
        public const string ExpeditionStart = "Three minutes. You choose the road. I’ll keep up.";

        public static string Quest(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "I’d like a light on each bend of the path. Three should see us through the night.",
            NpcKind.Bram => "Four fired bricks and a steady hand. Think you could put that old hearth right?",
            NpcKind.Iri => "There’s a gap on my map below the kiln. Will you go down and see what’s there?",
            NpcKind.Della => "Bring two tuftbacks home. With a little patience we might see a calf by dawn.",
            NpcKind.Clara => "Compare a shard with the old kiln glass. Bring me two shards and a lumen crystal.",
            NpcKind.Kate => "Light the markers at the kiln. I’ll meet you and the crew there after dark.",
            NpcKind.Mara => "A guest lost a pack by the market road. Bring it here and I’ll save you a seat.",
            NpcKind.Owen => "Would you light my three windows? Come back tonight and see how the inn looks.",
            NpcKind.Tess => "Plant Brook Ribbon in shallow water. Bring me a clipping from your first trim.",
            NpcKind.Ben => "Set a pole by the dry way out. Three lights along the bank will finish the job.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string Barter(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Cup a hand round the flame until it catches. There you go.",
            NpcKind.Bram => "Square corners. Nice and sound. Go on, take it.",
            NpcKind.Iri => "Keep these dry. You’ll thank me when you’re a long way down.",
            NpcKind.Della => "Let them smell the grain before you offer it.",
            NpcKind.Clara => "Here. Tilt it toward the sky and watch the edge.",
            NpcKind.Kate => "Keep those bandages handy. I’d rather you brought them back unused.",
            NpcKind.Mara => "That should keep you going. Come back and tell me where you got to.",
            NpcKind.Owen => "There you go. I wrapped it for the road.",
            NpcKind.Tess => "Keep the roots wet on the way back.",
            NpcKind.Ben => "That float should ride high even in a chop.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string Gift(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Resin from the old trees. I can smell it through the wrapping.",
            NpcKind.Bram => "Bronze. I had a job in mind for this the minute I saw it.",
            NpcKind.Iri => "A flare! I always use the last one a room too soon.",
            NpcKind.Della => "They’ll be at the gate as soon as they hear that grain rattle.",
            NpcKind.Clara => "You found a lumen crystal. Look at the little sun inside it.",
            NpcKind.Kate => "A field dressing. Someone’s been paying attention.",
            NpcKind.Mara => "Berries! Shall I tell you what Owen calls my last batch?",
            NpcKind.Owen => "Fresh flatbread. I’ll put the good butter out.",
            NpcKind.Tess => "A healthy cutting. I know just the spot for it.",
            NpcKind.Ben => "A good straight pole. I couldn’t have picked a better one.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string Apology(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "I’ll listen. It may take a while to feel easy with you again.",
            NpcKind.Bram => "Fair enough. Let’s see if your word holds this time.",
            NpcKind.Iri => "I’m glad you came back to say it. Give me a little time.",
            NpcKind.Della => "We can start small. I’ll notice what you do next.",
            NpcKind.Clara => "Thank you for saying it plainly. Now give it a little time.",
            NpcKind.Kate => "Good. Now show me I can rely on you.",
            NpcKind.Mara => "All right. I’d rather have a better story to tell about us.",
            NpcKind.Owen => "Pull up a chair. Talking it through is a start.",
            NpcKind.Tess => "I hear you. I’ll be watching for a change.",
            NpcKind.Ben => "Thanks for coming back. Let’s take it a day at a time.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string Initiative(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Walk back with me tonight? Just for the pleasure of it.",
            NpcKind.Bram => "I’ve put the kettle on for two. Would you stay a while?",
            NpcKind.Iri => "I found a view I’d like to share. Just us. How about it?",
            NpcKind.Della => "Clara and I have been talking. Would you like to tell us how you feel?",
            NpcKind.Clara => "I’m very fond of you. Would you like to sit down with Della and me?",
            NpcKind.Kate => "Think you can keep up with me on a date?",
            NpcKind.Mara => "Funny how often I find myself saving you a seat. Would you like a date?",
            NpcKind.Owen => "I’d like to cook for you one evening. Could we call it a date?",
            NpcKind.Tess => "I’d enjoy a little time alone with you. Would you like that too?",
            NpcKind.Ben => "How about a date on the landing? I know when it gets quiet.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string Attraction(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "I’d like to be more than friends, if you would too.",
            NpcKind.Bram => "Well. I was hoping you’d say that.",
            NpcKind.Iri => "You too? I had a whole speech ready.",
            NpcKind.Della => "I feel it too. Clara and I make these decisions together.",
            NpcKind.Clara => "I’d like that. Della and I will need to talk it through with you.",
            NpcKind.Kate => "About time. I like you too.",
            NpcKind.Mara => "Well, there goes my best kept secret.",
            NpcKind.Owen => "Then we’re of a mind. I’m glad.",
            NpcKind.Tess => "Good. I’m glad one of us said it.",
            NpcKind.Ben => "That’s a relief. I’ve been trying to tell you all week.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string Flirt(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "You’re the reason I keep taking the long way home.",
            NpcKind.Bram => "You’ve put me quite off my measurements.",
            NpcKind.Iri => "I’ll have to draw a little heart here on my map.",
            NpcKind.Della => "Now I see why Clara keeps smiling when you walk past.",
            NpcKind.Clara => "Do you always know just what to say to make me blush?",
            NpcKind.Kate => "Finally. I was starting to think I’d have to draw you a map.",
            NpcKind.Mara => "You’re trouble. Pull up a chair.",
            NpcKind.Owen => "Now you’ve got me grinning like a fool.",
            NpcKind.Tess => "Do that again and I’ll forget what I came down here for.",
            NpcKind.Ben => "Easy now. You’ll have me steering in circles.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string Date(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Meet me at the first lamp. I’ll be there.",
            NpcKind.Bram => "A date, then. I’ll shut the shop early.",
            NpcKind.Iri => "I know a good spot. I can even find it in daylight.",
            NpcKind.Della => "All three of us, then. I’ll meet you both in the garden.",
            NpcKind.Clara => "Let’s meet in the garden. Della, you and me.",
            NpcKind.Kate => "It’s a date. Don’t make me come looking for you.",
            NpcKind.Mara => "Meet me after closing. I’ll bring something nice.",
            NpcKind.Owen => "I’ll put a table by the fire for the two of us.",
            NpcKind.Tess => "Meet me by the water. Leave your tools at home.",
            NpcKind.Ben => "I’ll tie up early. It’s a date.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        // The Speak rotation: news, a tip, an anecdote, then a closing line.

        // Kate's opening lines once flirting, chosen by day.
        public static string KateChallenge(int variant) => variant switch
        {
            0 => "I usually get my way. Tonight I’d like a walk with you. Interested?",
            1 => "I was going to offer you a head start. Then you smiled at me, and now I want to see what you’ve got.",
            _ => "First one to the lights picks our next date. I already know where I’m taking you."
        };

        public static string QuestNews(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Last night someone walked in from the landing all by herself. Followed your lights the whole way.",
            NpcKind.Bram => "That hearth of yours has a good draw. I saved the first brick for the sill of my window.",
            NpcKind.Iri => "I’ve put your initials by the stairs on my map. I had to make the stairs a bit bigger.",
            NpcKind.Della => "Did you notice the little one trying to stand? All four feet seemed to have different plans.",
            NpcKind.Clara => "When the light hit your crystal I saw the same fleck of gold that’s in my pendant. Come and see.",
            NpcKind.Mara => "That trader came back for supper. I’ve saved you a seat beside her.",
            NpcKind.Owen => "Saw the lamps all the way from the market this morning. We had a full house.",
            NpcKind.Tess => "I planted your clipping across the pond. Now there are two beds.",
            NpcKind.Ben => "Owen’s already sending his guests along the route you marked.",
            NpcKind.Kate => "The crew came home together. That’s the part I’ll remember about you.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string Tip(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Hold a glowwick up when you hear trouble. Even a Veilpaw will turn tail. Just keep the wick dry.",
            NpcKind.Bram => "Got a guard with a split seam? Hold it up and bring me a piece of the stuff it’s made of.",
            NpcKind.Iri => "The steps are on the east side of the yard. Keep an eye on the middle number on your map as you go down.",
            NpcKind.Della => "If a Chimehorn calls at night, look where it’s facing. I trust those ears more than my own.",
            NpcKind.Clara => "Fire two measures of pale sand in a clay kiln for two glass shards. Take one to compare with the old work at the yard.",
            NpcKind.Mara => "Ask me what I’ve heard. I check each rumor before it goes on the board.",
            NpcKind.Owen => "The window light stays on. The spare bedroll is yours if you need a rest.",
            NpcKind.Tess => "Check for still water. A cutting will wait for the current to settle.",
            NpcKind.Ben => "Mark the bank first. A pretty view won’t help you climb a sheer wall.",
            NpcKind.Kate => "When a Dunewheel goes still, step aside. It can change its mind right up until it starts rolling.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string Anecdote(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Kate came in soaked to the boots at dawn. Still insisted she’d found a shortcut.",
            NpcKind.Bram => "Iri wants a kiln he can carry. I told him to draw me a road I can fold up first.",
            NpcKind.Iri => "I drew a perfect map of Mossroot once. Then Della pointed out I’d missed her entire garden.",
            NpcKind.Della => "Clara says I talk to my plants. Well, she talks to molten glass. At least mine have ears of grain.",
            NpcKind.Clara => "I made Della a vase for a single stem. She found a flower so tall we had to put it on the floor.",
            NpcKind.Mara => "Iri sketched the whole inn on a napkin. Didn’t leave room for the kitchen.",
            NpcKind.Owen => "Mara could tell you the name of every traveler here. I just remember their breakfasts.",
            NpcKind.Tess => "Della calls them underwater flowers. Try telling that to a hungry terrapin.",
            NpcKind.Ben => "I built that pier twice. First time, the river had other plans.",
            NpcKind.Kate => "Nell thinks my shortcut crosses a stream. It does. Most days you can jump it.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        // The closing turn below close friendship.
        public static string Musing(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Take a wick. Walk out to the last lit stone and look back. That’s how you know where to put the next one.",
            NpcKind.Bram => "A cold kiln still has a story. Follow the bricks and I’ll help you hear it.",
            NpcKind.Iri => "A blank patch on my map is an invitation. Care to see what’s under this one?",
            NpcKind.Della => "Let them come to you. Bring grain for a tuftback and berries for a sailbill. Then come back tomorrow.",
            NpcKind.Clara => "See the light in this pendant? My grandmother taught me to catch it in glass.",
            NpcKind.Mara => "Save me a seat by the door. I like to know who’s coming in.",
            NpcKind.Owen => "Wipe your boots and come in. There’s always room by the hearth.",
            NpcKind.Tess => "Leave the crown when you trim. Tomorrow’s garden starts there.",
            NpcKind.Ben => "Everyone plans how to get in the water. Plan how you’re getting out.",
            NpcKind.Kate => "I like a challenge. Take the lead up to the kiln and let’s see how you do.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        // The closing turn for close friends. Mara, Owen, Tess and Ben share a
        // confidence instead (NpcSimulation.Confidence).
        public static string Fondness(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Bram still leaves a lamp in the window for me. Some nights I take the long way just to see it.",
            NpcKind.Bram => "My wife could hear a crack in glass from the next room. Clara does that too.",
            NpcKind.Iri => "Kate says she pulled me out. My map got us both home. Call it a draw.",
            NpcKind.Della => "Clara made that little lamp for our first walk. I’ve replaced the handle twice.",
            NpcKind.Clara => "Della knows every flower on the path. I know which ones she stops to smell.",
            NpcKind.Kate => "I’ll walk with you. If the crew falls behind, we turn back for them. Agreed?",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }
}
