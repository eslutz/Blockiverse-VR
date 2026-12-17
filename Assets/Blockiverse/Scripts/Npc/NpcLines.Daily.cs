using System;

namespace Blockiverse.Npc
{
    // The host selects the event. The speaker remembers their own trade,
    // task and preferred way of putting things right.
    static partial class NpcLines
    {
        public static string Remember(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "You remembered the last lamp. That’s the one I turn around to check twice.",
            NpcKind.Bram => "You remembered I like a repair. There’s a history in all those little scratches.",
            NpcKind.Iri => "Yes! A blank patch on a map. You do know me.",
            NpcKind.Della => "You remembered the little ones. They come closer if you sit down first.",
            NpcKind.Clara => "Beacon glass, yes! Do you remember how the blue came through after the rain?",
            NpcKind.Kate => "Everyone home. I’m glad you remember what matters on a patrol.",
            NpcKind.Mara => "You remembered! A good story buys you a longer seat here than a full purse.",
            NpcKind.Owen => "A place for every traveler. Even the ones who turn up with six muddy dogs.",
            NpcKind.Tess => "That’s right. One cutting in the bed, another tucked away for a dry spell.",
            NpcKind.Ben => "You remembered the landing. People forget how good solid ground can feel.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string Help(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "A fresh wick! That saves me a climb down the bank before dark.",
            NpcKind.Bram => "That brick’s still warm. Here, set it beside the hearth.",
            NpcKind.Iri => "Just the plank I needed. You can still see the grain under all this chalk.",
            NpcKind.Della => "Perfect. The shy one will take a berry straight from your hand.",
            NpcKind.Clara => "Look how the light travels along that edge. This piece will do beautifully.",
            NpcKind.Kate => "One more ration. Good. We can stay out until the last one’s back.",
            NpcKind.Mara => "Fresh bread! Hide the end piece for me before Owen sees it.",
            NpcKind.Owen => "Enough grain for the morning loaves. You’ve just saved me a trip to market.",
            NpcKind.Tess => "A few strands will hold a whole bed in place. Thanks for bringing these.",
            NpcKind.Ben => "Good strong cord. Give me a minute and I’ll have that line tied off.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string Amends(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "That binding will hold the lamp steady. Thank you for staying to help.",
            NpcKind.Bram => "That handle’s got a proper grip again. It’s a start.",
            NpcKind.Iri => "Look at that. My maps finally stay rolled up. I’m glad you came back.",
            NpcKind.Della => "The gate’s tied up again. We can give each other a little time now.",
            NpcKind.Clara => "That should keep my glass from knocking together. Thank you for taking care.",
            NpcKind.Kate => "The pack will hold. Keep showing up like this, and we’ll be all right.",
            NpcKind.Mara => "My tray’s as good as new. Pull up a chair. We’ve got a bit of talking to do.",
            NpcKind.Owen => "The rush mat’s holding together again. I appreciate the effort.",
            NpcKind.Tess => "That knot will keep the cuttings together. Let’s see how it holds.",
            NpcKind.Ben => "The line’s sound again. I think we can build on that.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string Promise(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Bring me a glowwick within two days. I’ll save you the lamp by the bend.",
            NpcKind.Bram => "One fired brick, within two days. I’ll leave the mortar dry until then.",
            NpcKind.Iri => "A plank within two days? Lovely. I’ll get the measurements.",
            NpcKind.Della => "One berry cluster within two days, then. I’ll keep an eye out for you.",
            NpcKind.Clara => "A glass shard within two days. I know just the color I want to try.",
            NpcKind.Kate => "One trail ration. Two days. I’ll count on you.",
            NpcKind.Mara => "Flatbread within two days? Good. I’ll take you at your word.",
            NpcKind.Owen => "Bring a bundle of grain within two days. I’ll make room in the pantry.",
            NpcKind.Tess => "I’ll need that reed fiber within two days, while the bed’s still soft.",
            NpcKind.Ben => "A length of cord within two days. I’ll keep a spot for you on the dock.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string KeptPromise(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "There you are, with the wick you promised. Let’s get this lamp lit.",
            NpcKind.Bram => "One brick, right on time. I can plan around a person like you.",
            NpcKind.Iri => "You brought it! I’ve already drawn in the plank. Bit optimistic of me.",
            NpcKind.Della => "Just as you promised. There’s a little nose already twitching at the berries.",
            NpcKind.Clara => "The shard you promised! I’ll leave the bright edge just as it is.",
            NpcKind.Kate => "I said you’d make it. Nice to be proved right.",
            NpcKind.Mara => "Bread, right on time. Now I owe Owen a very embarrassing apology.",
            NpcKind.Owen => "Here’s the grain you promised. I’ll have the dough rising by morning.",
            NpcKind.Tess => "Right on time. Let’s tie these down before the current gets them.",
            NpcKind.Ben => "The cord, as promised. That’s a good feeling, knowing I can count on you.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string Favor(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Here’s something for the road. I’d like to see you back for supper.",
            NpcKind.Bram => "Take this for the road. Hard to do good work on an empty stomach.",
            NpcKind.Iri => "An extra ration for you. Try to eat it before you’re halfway up a cliff.",
            NpcKind.Della => "I packed a little something for you this time. The herd’s had plenty.",
            NpcKind.Clara => "I set some lunch aside for you. Come sit by the window when you’re ready.",
            NpcKind.Kate => "Take the spare ration. I know you. You’ll find a longer way home.",
            NpcKind.Mara => "Here, I wrapped you some lunch. Don’t tell the others how big your piece is.",
            NpcKind.Owen => "I always pack one extra. Today I had you in mind.",
            NpcKind.Tess => "Here’s lunch. Sit down to eat it, will you? The garden can wait.",
            NpcKind.Ben => "Something for the crossing. I’ve tied it up tight in case you get wet.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string Reassure(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Thank you. I was afraid I’d read the whole thing wrong.",
            NpcKind.Bram => "Good to hear it said plainly. I’ve been turning it over all night.",
            NpcKind.Iri => "Oh, good. I had drawn up about six ways this could go.",
            NpcKind.Della => "That helps. I’d like to sit with you a little longer.",
            NpcKind.Clara => "I’m glad you said that. I was starting to feel a little lost.",
            NpcKind.Kate => "Look at me when you say that. There. I believe you.",
            NpcKind.Mara => "Good. I’d rather hear it from you than have to guess across a crowded room.",
            NpcKind.Owen => "That takes a weight off me. Come sit a minute.",
            NpcKind.Tess => "Thanks for being clear with me. I needed that.",
            NpcKind.Ben => "All right. I can breathe a little easier now.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string Disclose(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "I’m glad we can talk about who matters to us.",
            NpcKind.Bram => "Thank you for telling me yourself. I value that.",
            NpcKind.Iri => "I appreciate knowing where we stand. Less guesswork that way.",
            NpcKind.Della => "Thank you for trusting me with that. Let’s keep talking.",
            NpcKind.Clara => "I’m listening. I’d like us to be able to speak freely about this.",
            NpcKind.Kate => "I’d rather hear it straight from you. Thank you.",
            NpcKind.Mara => "No rumors, then. Just the two of us talking. I like that.",
            NpcKind.Owen => "That’s a conversation worth making time for. Thank you.",
            NpcKind.Tess => "I like to know where I stand. Thank you for telling me.",
            NpcKind.Ben => "Thanks for telling me. We can talk it through as we go.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }
}
