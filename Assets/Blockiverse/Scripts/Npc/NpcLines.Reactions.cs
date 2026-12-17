using System;

namespace Blockiverse.Npc
{
    static partial class NpcLines
    {
        public static string Space(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "I need some space. If you want to make amends, I’ll listen.",
            NpcKind.Bram => "I put the tools down when I’m angry. If you came to put things right, start there.",
            NpcKind.Iri => "I’ve been taking the long way round to avoid you. Is there something you want to say?",
            NpcKind.Della => "I’m still upset. We can talk about what happened if you’re ready to listen.",
            NpcKind.Clara => "I’d like a little distance. An honest apology would help.",
            NpcKind.Kate => "Keep your distance. If you’re here to own up to it, I’m listening.",
            NpcKind.Mara => "I can put on a smile for a roomful of guests. I can’t do that for you today.",
            NpcKind.Owen => "People can always come in out of the cold. You and I still have something to settle.",
            NpcKind.Tess => "Give me some room. I’ll hear you out if you’ve come to make amends.",
            NpcKind.Ben => "I’ve been hoping you’d come back with an apology. Have you?",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string Wary(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Let’s keep this brief.",
            NpcKind.Bram => "Make it quick. I’ve got a seam to finish.",
            NpcKind.Iri => "I’m on my way out. What is it?",
            NpcKind.Della => "Softly, please. What do you need?",
            NpcKind.Clara => "I only have a moment.",
            NpcKind.Kate => "Get to the point.",
            NpcKind.Mara => "I’ve got a full room. What’ll it be?",
            NpcKind.Owen => "If it’s important, go on.",
            NpcKind.Tess => "Can this wait until I’m done here?",
            NpcKind.Ben => "Say your piece. The river won’t wait.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string Uneasy(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "I’ve been feeling a little left out. Can we talk about where we stand?",
            NpcKind.Bram => "I’d rather ask than guess. Are we still keeping the promise we made?",
            NpcKind.Iri => "I thought I knew where we were headed. Can we talk it over?",
            NpcKind.Della => "I feel a little left out. Could we sit down and talk?",
            NpcKind.Clara => "I’d like to know how you see your place with Della and me. I’ve been wondering.",
            NpcKind.Kate => "I don’t much like guessing where I stand with you. Tell me straight.",
            NpcKind.Mara => "Funny. I know everyone else’s business and I’m not sure where I stand with you.",
            NpcKind.Owen => "I miss the time we had together. Could we make a little more?",
            NpcKind.Tess => "I’m uneasy about our agreement. Will you talk it through with me?",
            NpcKind.Ben => "I’ve been wondering what you want from us. I’d like to hear it from you.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string Refuse(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "No favors today. We can still talk about making things right.",
            NpcKind.Bram => "The bench is closed to you. I’ll still hear an apology.",
            NpcKind.Iri => "No more side trips. We ought to talk about what happened first.",
            NpcKind.Della => "I can’t do you a favor today. We could make a start on mending things.",
            NpcKind.Clara => "No commissions for now. I’m willing to talk about what happened.",
            NpcKind.Kate => "That’s a no. You can start by making things right.",
            NpcKind.Mara => "I’m done doing favors. We can still talk, if you mean it.",
            NpcKind.Owen => "You can come in out of the weather. We need to sort this out before I do more.",
            NpcKind.Tess => "Nothing from my beds today. We can talk about making amends.",
            NpcKind.Ben => "Let’s get things right between us before you ask me for a favor.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string Appreciation(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "That’s kind of you to notice.",
            NpcKind.Bram => "Well. Someone noticed the join after all.",
            NpcKind.Iri => "You saw that? I was hoping you would.",
            NpcKind.Della => "Oh, thank you. That means a great deal.",
            NpcKind.Clara => "How lovely of you to say so.",
            NpcKind.Kate => "I’ll take the compliment. You can keep them coming.",
            NpcKind.Mara => "Careful, I’ll start believing you.",
            NpcKind.Owen => "Thank you. Made my day a bit easier, that did.",
            NpcKind.Tess => "I appreciate that. It took a few tries.",
            NpcKind.Ben => "Thanks. Looks easy from the bank, doesn’t it?",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string Hurt(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "That hurt. I’m asking you to stop.",
            NpcKind.Bram => "I heard you. Once was plenty.",
            NpcKind.Iri => "I thought we were having a laugh. That went too far.",
            NpcKind.Della => "Please stop. That was unkind.",
            NpcKind.Clara => "That was cruel. I’d like you to stop.",
            NpcKind.Kate => "Enough. Don’t speak to me like that again.",
            NpcKind.Mara => "I know a joke when I hear one. That hurt.",
            NpcKind.Owen => "That’s enough. We speak to each other with respect here.",
            NpcKind.Tess => "Stop. I’m not going to stand here and take that.",
            NpcKind.Ben => "That stung. Let’s leave it there.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string Friends(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Of course. I’m glad we’re friends.",
            NpcKind.Bram => "Friends, then. Kettle’s still on.",
            NpcKind.Iri => "Friends it is. You’re still my first pick for an expedition.",
            NpcKind.Della => "Of course. Clara and I are glad to have you as a friend.",
            NpcKind.Clara => "Thank you for being clear. Your friendship means a lot to Della and me.",
            NpcKind.Kate => "Friends. I can do that. You’re still coming on patrol, right?",
            NpcKind.Mara => "Friends it is. Your seat’s still yours.",
            NpcKind.Owen => "That suits me. You’re always welcome at my table.",
            NpcKind.Tess => "Thanks for telling me straight. I’m glad we’re friends.",
            NpcKind.Ben => "Of course. There’s always room for a friend on my deck.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }
}
