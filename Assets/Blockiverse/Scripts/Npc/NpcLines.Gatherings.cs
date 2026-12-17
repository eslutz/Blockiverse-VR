using System;

namespace Blockiverse.Npc
{
    static partial class NpcLines
    {
        public static string NoGroup(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Let’s agree on who’s coming together first.",
            NpcKind.Bram => "Settle who’s in the group before we make plans.",
            NpcKind.Iri => "We need a group before we can set out.",
            NpcKind.Della => "Let’s make sure we all want to be together first.",
            NpcKind.Clara => "We’ll need to agree on a group first.",
            NpcKind.Kate => "Get everyone’s agreement before we make plans.",
            NpcKind.Mara => "Let’s agree who’s at the table first.",
            NpcKind.Owen => "I’m happy to see you on your own. I won’t join a group.",
            NpcKind.Tess => "We need an agreement before we plan something together.",
            NpcKind.Ben => "Let’s get the group together before we plan the day.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string GroupTomorrow(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Someone needs a quiet evening. We can ask again tomorrow.",
            NpcKind.Bram => "Give folks a day. Ask again tomorrow.",
            NpcKind.Iri => "We’re not all ready. Try tomorrow?",
            NpcKind.Della => "Let’s give everyone some breathing room until tomorrow.",
            NpcKind.Clara => "We could use a little time. Let’s ask again tomorrow.",
            NpcKind.Kate => "We wait until everyone’s ready. Check again tomorrow.",
            NpcKind.Mara => "Let’s give it a night and see how everyone feels tomorrow.",
            NpcKind.Tess => "Give everyone a day to think. We’ll check again tomorrow.",
            NpcKind.Ben => "Let’s wait till tomorrow and ask everyone again.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string BringBread(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Could you bring a flatbread? We can share it.",
            NpcKind.Bram => "Bring a flatbread along. I’ll cut it.",
            NpcKind.Iri => "One flatbread for everyone to share. Can you bring it?",
            NpcKind.Della => "Will you bring a flatbread to pass around?",
            NpcKind.Clara => "Bring a flatbread, won’t you? We’ll break it together.",
            NpcKind.Kate => "Bring a flatbread. Enough to share.",
            NpcKind.Mara => "Pick up a flatbread for the table, will you?",
            NpcKind.Tess => "Can you bring the flatbread for our meal?",
            NpcKind.Ben => "A flatbread would do us nicely. Will you bring one?",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string Gather(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Let’s meet there. I’ll round up the others.",
            NpcKind.Bram => "Right. I’ll pass the word along. Meet us there.",
            NpcKind.Iri => "I’ll go get everyone. See you there!",
            NpcKind.Della => "I’ll tell the others where to meet us.",
            NpcKind.Clara => "I’ll collect everyone. See you at the meeting place.",
            NpcKind.Kate => "I’ll get the others. See you there.",
            NpcKind.Mara => "I’ll tell everyone. Save me a spot!",
            NpcKind.Tess => "I’ll make sure everyone knows where to go. Meet us there.",
            NpcKind.Ben => "I’ll let the others know. We’ll meet you there.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string AnotherDay(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "I’d like to keep a little time for us tomorrow.",
            NpcKind.Bram => "Good day, that. Let’s save the rest for tomorrow.",
            NpcKind.Iri => "Another adventure? Tomorrow, I promise.",
            NpcKind.Della => "I loved today. Let’s leave a little for tomorrow.",
            NpcKind.Clara => "I want to enjoy the memory of today. Ask again tomorrow.",
            NpcKind.Kate => "You’re keen. Save a little energy for tomorrow.",
            NpcKind.Mara => "Tomorrow, lovely. Give me time to miss you.",
            NpcKind.Owen => "Today was a good one. Let’s make plans tomorrow.",
            NpcKind.Tess => "I’ve enjoyed today. Let’s wait till tomorrow.",
            NpcKind.Ben => "Let’s call it a day. I’ll see you tomorrow.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string FinishFirst(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Help me light the bends in the path before we go.",
            NpcKind.Bram => "Let’s get that hearth working first.",
            NpcKind.Iri => "Show me what you found below the kiln first.",
            NpcKind.Della => "I want to see the new calf settled before we go.",
            NpcKind.Clara => "Could we finish that piece of glass first?",
            NpcKind.Kate => "Help me get the crew back safely first.",
            NpcKind.Mara => "We’ve still got a missing pack to find first.",
            NpcKind.Owen => "Help me get the windows lit first.",
            NpcKind.Tess => "Let’s finish your first bed of Brook Ribbon before we start another.",
            NpcKind.Ben => "Give me a hand marking the landing first.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string WaitForVisit(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "A little longer. Let’s wait until we’re all in place.",
            NpcKind.Bram => "Let’s get everyone there before we start.",
            NpcKind.Iri => "Let’s wait here till everyone catches up.",
            NpcKind.Della => "Let’s give everyone a chance to arrive.",
            NpcKind.Clara => "I’d like us all to be there before we begin.",
            NpcKind.Kate => "Hold up. We start when everyone’s there.",
            NpcKind.Mara => "A moment, please. I’d hate anyone to miss this.",
            NpcKind.Owen => "We’ll start once we’re both there.",
            NpcKind.Tess => "Let’s wait until everyone’s in the right spot.",
            NpcKind.Ben => "Wait till we’re all there, then we’ll start.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }
}
