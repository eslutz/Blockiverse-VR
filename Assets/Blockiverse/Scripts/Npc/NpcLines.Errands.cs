using System;

namespace Blockiverse.Npc
{
    static partial class NpcLines
    {
        public static string DoneAlready(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "I remember. Those lights are still my favorite part of the walk.",
            NpcKind.Bram => "We settled up on that job. Good work, too.",
            NpcKind.Iri => "It’s on my map already. See your mark?",
            NpcKind.Della => "You’ve done your part. Give yourself a little rest.",
            NpcKind.Clara => "Your work is finished. I’m still grateful.",
            NpcKind.Kate => "That one’s done. I don’t forget who came through for us.",
            NpcKind.Mara => "I’ve put a tick by your name. In ink, even.",
            NpcKind.Owen => "You’ve seen to that for me already. Thank you kindly.",
            NpcKind.Tess => "All taken care of. I checked on it this morning.",
            NpcKind.Ben => "We finished that job together. You did well.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string RewardSpace(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Make a little room in your pack. I have something for you.",
            NpcKind.Bram => "Pack’s full. I’ll set your share aside.",
            NpcKind.Iri => "Where are you going to put this? Try shifting a few things.",
            NpcKind.Della => "You’ll need some room for what I’ve got for you.",
            NpcKind.Clara => "Clear a space in your bag. I’d like this to get home in one piece.",
            NpcKind.Kate => "Find room for your share. You earned it.",
            NpcKind.Mara => "I saved you something. You’ll have to empty a pocket first.",
            NpcKind.Owen => "Set a few things down. I’d like you to have this.",
            NpcKind.Tess => "Keep a space in that pack for your payment.",
            NpcKind.Ben => "Lighten that load a bit, then come back for your share.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string TradeCost(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "I’ll need a resin knot for the wicks.",
            NpcKind.Bram => "I’m short of clay. Bring me enough for the trade.",
            NpcKind.Iri => "A glass shard for the trade. Have a look in your pack.",
            NpcKind.Della => "Could you bring the reed fiber first? I use it for bedding.",
            NpcKind.Clara => "I need the glass shards before we can trade.",
            NpcKind.Kate => "I’ll take fiber cord for the bandages. Bring enough for the trade.",
            NpcKind.Mara => "Still a few berries short. I can’t squeeze juice out of the basket.",
            NpcKind.Owen => "I’ll need the grain first. Have you enough for a batch?",
            NpcKind.Tess => "Bring the full bundle of reed fiber. Then we can trade.",
            NpcKind.Ben => "A little more cord and we’ve got a deal.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string InnCost(NpcKind kind) => kind switch
        {
            NpcKind.Mara => "I need a bit more grain for supper. Hungry crowd tonight.",
            NpcKind.Owen => "Berry clusters for the raw morsels, please. I’m making jam.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string InnServed(NpcKind kind) => kind switch
        {
            NpcKind.Mara => "Here’s your supper. Saved you the crispy bits.",
            NpcKind.Owen => "There you go. Cook those morsels over a good steady fire.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string PackFull(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "You’re packed tight. Make a little space first.",
            NpcKind.Bram => "That bag won’t shut. Take something out.",
            NpcKind.Iri => "Any space in there? Even the side pocket’s full.",
            NpcKind.Della => "Set something down first. Your pack is full.",
            NpcKind.Clara => "Could you clear a space in your pack?",
            NpcKind.Kate => "No room in there. What are you carrying, rocks?",
            NpcKind.Mara => "You’ll need a bigger pocket. Or an emptier one.",
            NpcKind.Owen => "Best make room before I hand this over.",
            NpcKind.Tess => "Nothing else will fit. Clear a spot first.",
            NpcKind.Ben => "One more thing and those straps will go. Unpack a little.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string Enough(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "I think we’ve said enough about that for today.",
            NpcKind.Bram => "That’ll do for now.",
            NpcKind.Iri => "Let’s turn the page on that one.",
            NpcKind.Della => "I’d like a quiet moment now, please.",
            NpcKind.Clara => "Shall we let that rest for a while?",
            NpcKind.Kate => "We’ve covered that ground.",
            NpcKind.Mara => "I think that story’s had its turn.",
            NpcKind.Owen => "Let’s give that a rest for today.",
            NpcKind.Tess => "I’m going to leave it there.",
            NpcKind.Ben => "How about we let that drift for a bit?",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string AlreadyHelped(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "You’ve helped plenty today. Save some for yourself.",
            NpcKind.Bram => "You’ve put in a good day already.",
            NpcKind.Iri => "Once today is plenty. Save your energy for the climb.",
            NpcKind.Della => "You’ve done so much today. Go and put your feet up.",
            NpcKind.Clara => "That was more than enough for one day. Thank you.",
            NpcKind.Kate => "You’ve done your bit today. Take a break.",
            NpcKind.Mara => "You’ve paid your way today, twice over.",
            NpcKind.Owen => "You’ve earned a rest today, friend.",
            NpcKind.Tess => "That’ll see me through the day. Keep the rest.",
            NpcKind.Ben => "Plenty for today. Give those hands a rest.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string MissingItem(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Bring it by when you have it. I’ll be on my rounds.",
            NpcKind.Bram => "I’ll need the thing itself. Come back when you’ve got it.",
            NpcKind.Iri => "You’ll have to bring it along next time.",
            NpcKind.Della => "I can wait until you’ve found it.",
            NpcKind.Clara => "I’d like to see it. Bring it with you next time.",
            NpcKind.Kate => "Get it first, then come find me.",
            NpcKind.Mara => "Can you bring it over when you get a chance?",
            NpcKind.Owen => "Drop it by the inn when you’ve got it.",
            NpcKind.Tess => "I’ll get started once you bring it over.",
            NpcKind.Ben => "I’m here most days. Bring it along when you can.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string TalkFirst(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Stay a moment. Let’s talk before we do that.",
            NpcKind.Bram => "A word first, if you don’t mind.",
            NpcKind.Iri => "Wait, can we talk first?",
            NpcKind.Della => "I think we should have a little talk first.",
            NpcKind.Clara => "May we speak before we go on?",
            NpcKind.Kate => "Hold on. You and I should talk.",
            NpcKind.Mara => "How about a word before we start?",
            NpcKind.Owen => "Let’s sit and talk it over first.",
            NpcKind.Tess => "I’d like to talk about this first.",
            NpcKind.Ben => "Can we have a quick chat before we start?",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string TakeSpace(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Thank you. Come see me tomorrow.",
            NpcKind.Bram => "Good. I could use the quiet till tomorrow.",
            NpcKind.Iri => "Thanks. Tomorrow I’ll have a clearer head.",
            NpcKind.Della => "That helps. Let’s have a word tomorrow.",
            NpcKind.Clara => "I appreciate that. I’ll see you tomorrow.",
            NpcKind.Kate => "Thanks for hearing me. Tomorrow, then.",
            NpcKind.Mara => "I’ll be better company tomorrow. Thank you.",
            NpcKind.Owen => "Thanks for understanding. We can talk tomorrow.",
            NpcKind.Tess => "I need today to myself. Thank you for listening.",
            NpcKind.Ben => "I’ll take a day to think. See you tomorrow.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string AskWork(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Ask me about my rounds first.",
            NpcKind.Bram => "Have you asked about the work at the kiln?",
            NpcKind.Iri => "You should ask what I’m mapping first.",
            NpcKind.Della => "Ask me about the herd. That’s a good place to start.",
            NpcKind.Clara => "Let me tell you about my glasswork first.",
            NpcKind.Kate => "Ask me what the patrol needs first.",
            NpcKind.Mara => "First, ask me what’s keeping me busy at the inn.",
            NpcKind.Owen => "Ask about the work here. I’ve a job you could help with.",
            NpcKind.Tess => "You might ask what I’m growing down at the landing.",
            NpcKind.Ben => "Start by asking about the ferry work.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string AcceptClarification(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Oh. I hear you now. Thank you for explaining.",
            NpcKind.Bram => "Took it the wrong way, did I? Thanks for clearing it up.",
            NpcKind.Iri => "Ah, that makes more sense. Thanks for telling me.",
            NpcKind.Della => "I’m glad you took the time to explain.",
            NpcKind.Clara => "I understand you better now. Thank you.",
            NpcKind.Kate => "All right. I hear what you meant.",
            NpcKind.Mara => "Ah. There was a whole other meaning in there. Thanks.",
            NpcKind.Owen => "I see what you meant. I’m glad we talked.",
            NpcKind.Tess => "Thanks for saying it another way. That’s clearer.",
            NpcKind.Ben => "Good thing we sorted that out. Thanks.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string OnePromise(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "One promise at a time. Let’s see where today leaves us.",
            NpcKind.Bram => "One job at a time. Finish the first.",
            NpcKind.Iri => "Let’s keep to one promise at a time.",
            NpcKind.Della => "One promise is plenty for now.",
            NpcKind.Clara => "Let’s give one promise our full attention.",
            NpcKind.Kate => "One promise. Make it count.",
            NpcKind.Mara => "One at a time. I’m keeping track.",
            NpcKind.Owen => "Let’s see one commitment through before we start another.",
            NpcKind.Tess => "No more promises today. One will do.",
            NpcKind.Ben => "Let’s take those promises one at a time.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string NothingDue(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "I wasn’t expecting a delivery today.",
            NpcKind.Bram => "Nothing on order from you.",
            NpcKind.Iri => "I checked my list. Nothing due from you.",
            NpcKind.Della => "You don’t owe me a delivery.",
            NpcKind.Clara => "I’ve no delivery marked down for you.",
            NpcKind.Kate => "Nothing due. You’re clear.",
            NpcKind.Mara => "I’d remember if I’d ordered something from you.",
            NpcKind.Owen => "No deliveries owing here, friend.",
            NpcKind.Tess => "I’m all set. There’s nothing due.",
            NpcKind.Ben => "Looks like you’re off delivery duty.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string TooSoon(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Give us a little time to get to know each other.",
            NpcKind.Bram => "Some things I only tell old friends.",
            NpcKind.Iri => "Maybe when we’ve been out on a few more trails together.",
            NpcKind.Della => "I’d rather we got to know each other first.",
            NpcKind.Clara => "There are things I save for people I know well.",
            NpcKind.Kate => "Give it time. We’re still getting to know each other.",
            NpcKind.Mara => "I like to know who’s listening before I tell that story.",
            NpcKind.Owen => "I keep a few stories for close company.",
            NpcKind.Tess => "I’d like to know you better before I answer that.",
            NpcKind.Ben => "Ask me again when we know each other better.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }
}
