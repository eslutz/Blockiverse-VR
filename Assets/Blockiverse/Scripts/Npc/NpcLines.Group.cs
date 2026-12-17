using System;

namespace Blockiverse.Npc
{
    static partial class NpcLines
    {
        public static string SetAside(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "We’ll leave it for now. I’m glad you told me.",
            NpcKind.Bram => "Fair enough. We’ll leave it there.",
            NpcKind.Iri => "All right. I’ll cross that plan off.",
            NpcKind.Della => "Of course. We can let that go.",
            NpcKind.Clara => "We’ll put that idea aside. I understand.",
            NpcKind.Kate => "Then it’s off. Thanks for saying so.",
            NpcKind.Mara => "We’ll set that idea aside. No hard feelings.",
            NpcKind.Owen => "We can call it off. You’re still welcome here.",
            NpcKind.Tess => "All right. We’ll leave things as they are.",
            NpcKind.Ben => "Change of plans, then. That’s fine by me.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string DeclineGroup(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "That’s more than I’m ready to promise.",
            NpcKind.Bram => "I can’t agree to that today.",
            NpcKind.Iri => "I like the idea, but I’m not ready.",
            NpcKind.Della => "I’m not ready to open our circle like that.",
            NpcKind.Clara => "I need more time to think about what that would mean for us.",
            NpcKind.Kate => "I know when I’m ready. I’m not there yet.",
            NpcKind.Mara => "I can’t give you a yes right now.",
            NpcKind.Owen => "Thank you for asking. A group relationship isn’t for me.",
            NpcKind.Tess => "I need to sit with the idea a little longer.",
            NpcKind.Ben => "I’d like to take more time before we do that.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string AskEveryone(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Let’s make sure every one of us has a chance to answer.",
            NpcKind.Bram => "Best hear it from each person in their own words.",
            NpcKind.Iri => "Ask each of us again, now that we know who’s interested.",
            NpcKind.Della => "Please ask Clara too. Each of us should answer for ourselves.",
            NpcKind.Clara => "Della and I will each answer for ourselves. Ask everyone, won’t you?",
            NpcKind.Kate => "Ask each of us. Even the ones you think you know.",
            NpcKind.Mara => "A question for every person at the table, then.",
            NpcKind.Tess => "Please check with every person involved before we decide.",
            NpcKind.Ben => "Go round and ask everyone. Then let’s see where we stand.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string ChoosePartners(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Let’s start by deciding who else to ask.",
            NpcKind.Bram => "Who’s in this with us? Ask them first.",
            NpcKind.Iri => "Hang on, who else are we asking?",
            NpcKind.Della => "We need to agree on who to ask first.",
            NpcKind.Clara => "Let’s name everyone we want to invite first.",
            NpcKind.Kate => "Who else? Give me a name before I answer.",
            NpcKind.Mara => "A little early to say. Who else are you asking?",
            NpcKind.Tess => "First, decide who you want to invite.",
            NpcKind.Ben => "Who are you thinking of asking besides me?",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string PriorAgreement(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "There’s a promise you need to talk through first.",
            NpcKind.Bram => "You gave your word. Go speak to the person you gave it to.",
            NpcKind.Iri => "Sort things out with your partner before you ask us.",
            NpcKind.Della => "Please talk to your partner about the promise you made first.",
            NpcKind.Clara => "I need you to honor the agreement you already have.",
            NpcKind.Kate => "You made a promise. Go have that conversation first.",
            NpcKind.Mara => "Have you talked this over with the person you promised?",
            NpcKind.Tess => "Settle the agreement you made before we go any further.",
            NpcKind.Ben => "Talk it through with your partner first. You owe them that.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string RespectChoice(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Let’s pause here. Someone still needs time.",
            NpcKind.Bram => "If one of us isn’t sure, we wait.",
            NpcKind.Iri => "I’d like every one of us to be sure before we start.",
            NpcKind.Della => "It only works if we all feel safe saying yes or no.",
            NpcKind.Clara => "There’s someone who isn’t ready. We can give them room.",
            NpcKind.Kate => "One person hesitates, we stop. That’s the deal.",
            NpcKind.Mara => "We’ll leave it here until everyone’s sure.",
            NpcKind.Tess => "I want each of us to feel comfortable with this.",
            NpcKind.Ben => "Best wait until we’re all happy with the idea.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string AgreeToGroup(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "I’d like that, as long as everyone wants it too.",
            NpcKind.Bram => "Yes from me. I’ll wait for the others.",
            NpcKind.Iri => "Count me in if we all agree.",
            NpcKind.Della => "I’d like to say yes. I want to hear everyone’s answer too.",
            NpcKind.Clara => "My answer is yes, provided we all feel the same.",
            NpcKind.Kate => "You have my yes. You still need the others.",
            NpcKind.Mara => "If everyone’s in, so am I.",
            NpcKind.Tess => "I’d like to try, if the others choose it too.",
            NpcKind.Ben => "Yes, if that’s where we all want to go.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string WelcomeGroup(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "We’ve all said yes! Come close. I want to remember this.",
            NpcKind.Bram => "Every one of us said yes. I think that calls for the good tea.",
            NpcKind.Iri => "It’s unanimous! Where shall we go together first?",
            NpcKind.Della => "We all chose this. I’d love to spend the morning with everyone.",
            NpcKind.Clara => "We all said yes. I wish you could see the look on Della’s face!",
            NpcKind.Kate => "We’re all in. Come here, you.",
            NpcKind.Mara => "A yes from everyone! I’ve been saving a toast for this.",
            NpcKind.Tess => "We all agree. I’d like some time together, all of us.",
            NpcKind.Ben => "Everyone said yes! Think we can all fit on the landing?",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }
}
