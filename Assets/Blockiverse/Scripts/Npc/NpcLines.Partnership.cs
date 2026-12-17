using System;

namespace Blockiverse.Npc
{
    static partial class NpcLines
    {
        public static string Unavailable(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Let’s leave it there for now.",
            NpcKind.Bram => "Can’t do that just now.",
            NpcKind.Iri => "That’ll have to wait, I’m afraid.",
            NpcKind.Della => "I don’t think we can do that now.",
            NpcKind.Clara => "That isn’t possible at the moment.",
            NpcKind.Kate => "Can’t do that right now.",
            NpcKind.Mara => "That’s off the table for now.",
            NpcKind.Owen => "I’m afraid that won’t work today.",
            NpcKind.Tess => "That isn’t something we can do right now.",
            NpcKind.Ben => "No luck this time, I’m afraid.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string OpenToMore(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "We can take our time. I like walking with you.",
            NpcKind.Bram => "Let’s see where this goes, day by day.",
            NpcKind.Iri => "We can figure it out as we go.",
            NpcKind.Della => "We’ll take it gently, one day at a time.",
            NpcKind.Clara => "There’s no hurry. I like getting to know you.",
            NpcKind.Kate => "All right. One step at a time.",
            NpcKind.Mara => "Let’s see what happens. I like a good surprise.",
            NpcKind.Owen => "We’ll go as slowly as we like.",
            NpcKind.Tess => "We can leave the question open for now.",
            NpcKind.Ben => "I’m happy to take it slow.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string AtEase(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "You can put your mind at ease. We’re fine.",
            NpcKind.Bram => "We’re fine, you and I.",
            NpcKind.Iri => "I’m good. We’re good.",
            NpcKind.Della => "Everything’s all right between us.",
            NpcKind.Clara => "I feel quite sure of us, thank you.",
            NpcKind.Kate => "We’re good. I’d tell you if we weren’t.",
            NpcKind.Mara => "Oh, we’re all right. Thanks for checking.",
            NpcKind.Owen => "We’re on good terms. Rest easy.",
            NpcKind.Tess => "I’m comfortable with where we stand.",
            NpcKind.Ben => "There’s nothing weighing on me. We’re fine.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string PreferFriends(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "I’d like to keep this a friendship.",
            NpcKind.Bram => "I’m happier as friends.",
            NpcKind.Iri => "How about we keep things friendly?",
            NpcKind.Della => "I’d like us to stay friends, please.",
            NpcKind.Clara => "Friendship feels right to me.",
            NpcKind.Kate => "Let’s keep it friendly, you and me.",
            NpcKind.Mara => "We make good friends. I’d like to keep it that way.",
            NpcKind.Owen => "I’d be glad to stay friends with you.",
            NpcKind.Tess => "I’d prefer we stayed friends.",
            NpcKind.Ben => "Friends suits me just fine.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string DeclineArrangement(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "That’s not the kind of promise I want.",
            NpcKind.Bram => "I couldn’t be happy with that arrangement.",
            NpcKind.Iri => "That doesn’t feel right for me.",
            NpcKind.Kate => "That’s not a promise I can make.",
            NpcKind.Mara => "I’d be kidding us both if I agreed to that.",
            NpcKind.Owen => "That arrangement wouldn’t suit me.",
            NpcKind.Tess => "I don’t want that kind of relationship.",
            NpcKind.Ben => "I can’t see myself in that arrangement.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string PromiseLater(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "I’m fond of you. I need time before I can promise that.",
            NpcKind.Bram => "Give me time. I take a promise like that seriously.",
            NpcKind.Iri => "Can we slow down a little? I need time to think.",
            NpcKind.Kate => "When I give my word, I mean it. I need more time.",
            NpcKind.Mara => "That’s a big question. Can I have a little more time?",
            NpcKind.Owen => "I want to be certain before I give you my word.",
            NpcKind.Tess => "I’d like some more time to think this through.",
            NpcKind.Ben => "Let’s sit with it a while. I’m not ready yet.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string HonorPromises(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Please speak to the people you’ve made promises to first.",
            NpcKind.Bram => "Square things with your partners before you ask me.",
            NpcKind.Iri => "There are other people to talk to before we do this.",
            NpcKind.Kate => "Keep your word to the others. Talk to them first.",
            NpcKind.Mara => "Someone else has a say in this. Talk to them first.",
            NpcKind.Owen => "I won’t make that promise while another one stands.",
            NpcKind.Tess => "I need you to settle your other commitments first.",
            NpcKind.Ben => "Let’s make sure we’re clear with everyone else first.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string OpenPartners(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Yes. Let’s keep this open, and tell each other when our feelings change.",
            NpcKind.Iri => "Yes, an open partnership! Tell me how you’re feeling along the way.",
            NpcKind.Kate => "Yes. We can see other people. I want us to be honest with each other.",
            NpcKind.Mara => "I’d love that. An open partnership, and no secrets between us.",
            NpcKind.Owen => "Yes, we can be open. I’d like us to keep talking as things change.",
            NpcKind.Tess => "An open partnership suits me. Let’s check in with each other often.",
            NpcKind.Ben => "I’m in. An open partnership, and we talk if anything changes.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string ExclusivePartners(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Yes. I want it to be you and me, just us.",
            NpcKind.Bram => "Just you and me. That’s the promise I want to make.",
            NpcKind.Iri => "You and me, no one else. I’d love that!",
            NpcKind.Kate => "Yes. Just us. Now, are you going to make me ask for that dance?",
            NpcKind.Mara => "Just the two of us? Yes, and you can tell the whole inn!",
            NpcKind.Owen => "Yes. There’s only you for me.",
            NpcKind.Tess => "I’d like that very much. Just the two of us.",
            NpcKind.Ben => "Yes. You’re the only one I want to be with.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string TakeTime(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Let’s save a little for tomorrow’s walk.",
            NpcKind.Bram => "One thing at a time. Come round tomorrow.",
            NpcKind.Iri => "Save that question for tomorrow, will you?",
            NpcKind.Della => "Let’s sleep on it. Tomorrow’s soon enough.",
            NpcKind.Clara => "Give me tonight. Let’s talk again tomorrow.",
            NpcKind.Kate => "Slow down, charmer. Try me tomorrow.",
            NpcKind.Mara => "Leave me a little mystery for tomorrow.",
            NpcKind.Owen => "Let’s give it a night. We can talk tomorrow.",
            NpcKind.Tess => "I’d like to wait until tomorrow.",
            NpcKind.Ben => "We’ve got time. Come find me tomorrow.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }
}
