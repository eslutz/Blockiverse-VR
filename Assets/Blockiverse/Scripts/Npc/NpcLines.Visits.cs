using System;

namespace Blockiverse.Npc
{
    static partial class NpcLines
    {
        public static string MeetFor(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Walk with me to the last lamp. There’s something I want you to see.",
            NpcKind.Bram => "Bring those steady hands over to my bench. I’ve a little job for the two of us.",
            NpcKind.Iri => "Remember those stairs at the kiln? I found a draft down there. Come on!",
            NpcKind.Della => "Come down to the pen with us. Clara’s got a surprise for the little one.",
            NpcKind.Clara => "Come to my bench. I promised Della we’d let you choose the color.",
            NpcKind.Kate => "See that bend in the road? You and me. Last one there takes the late watch.",
            NpcKind.Mara => "The last guest’s gone. Come sit at the table by the window.",
            NpcKind.Owen => "What a night out there. Come help me get supper on.",
            NpcKind.Tess => "Let me show you a little patch of still water at the landing.",
            NpcKind.Ben => "Come out to the end of the dock. We’ve just got time to catch the sunset.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string GroupMoment(NpcKind kind, NpcRequest activity) => activity switch
        {
            NpcRequest.Meal => SharedMeal(kind),
            NpcRequest.Walk => SharedWalk(kind),
            NpcRequest.Garden => SharedGarden(kind),
            NpcRequest.Celebrate => Celebration(kind),
            NpcRequest.Excursion => SharedExcursion(kind),
            _ => throw new ArgumentOutOfRangeException(nameof(activity))
        };

        public static string SharedMeal(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Pass the bread this way. I like being able to see every face at the table.",
            NpcKind.Bram => "Who cut these slices? I can see daylight through mine.",
            NpcKind.Iri => "Somebody take the loaf off my map. Actually, leave it. It’s holding the corner down.",
            NpcKind.Della => "That last piece is for whoever’s still hungry. There’s no need to ask.",
            NpcKind.Clara => "See those little rainbows on the table? I’ve been trying to catch one in my cup.",
            NpcKind.Kate => "I’ll divide the bread. Anyone questioning my judgment can take the smallest piece.",
            NpcKind.Mara => "All right, who wants the crust? Excellent. Now we know who to invite next time.",
            NpcKind.Owen => "Tear off what you need and pass it along. We’ve time to sit together.",
            NpcKind.Tess => "Last time I ate at the water’s edge, a terrapin got half my lunch.",
            NpcKind.Ben => "Hands up if you’ve ever dropped your lunch overboard. I see I’m in good company.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string SharedWalk(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Keep walking. I’m going to turn around and watch us all in the lamplight.",
            NpcKind.Bram => "I like this pace. Even my bad knee’s got nothing to say about it.",
            NpcKind.Iri => "We could take that shortcut. It’s only twice as long.",
            NpcKind.Della => "If we all tread softly, the little ones will stop hiding when we come by.",
            NpcKind.Clara => "I do like the sound we make together. All those different steps.",
            NpcKind.Kate => "Just this once I’ll let someone else lead. Try to look less surprised.",
            NpcKind.Mara => "So this is what the road looks like from the other side of my window.",
            NpcKind.Owen => "Walk beside me a while. I’ve spent enough years out in front of a caravan.",
            NpcKind.Tess => "Listen to our boots. You can tell where the ground starts holding water.",
            NpcKind.Ben => "Let’s take the long way round. For once I haven’t promised anyone a crossing.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string SharedGarden(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "I’ll take the row along the path. I can check it on my rounds.",
            NpcKind.Bram => "Straight as a ruler. Well, straight as the ruler I lent Iri.",
            NpcKind.Iri => "Give me a moment. I’m drawing where we put everything this time.",
            NpcKind.Della => "Leave a little gap here. The hares were using this path long before we were.",
            NpcKind.Clara => "Let’s leave the glass markers low enough to catch the first light.",
            NpcKind.Kate => "I said I’d dig. Nobody said I had to keep the dirt off my boots.",
            NpcKind.Mara => "Grow something good, will you? I’ve already promised it a place on the menu.",
            NpcKind.Owen => "Just imagine the soup we’ll make from this patch.",
            NpcKind.Tess => "Easy with those roots. That’s it. Now let the water do the work.",
            NpcKind.Ben => "I can build a dock in a day. Waiting for a seed to sprout takes real patience.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string Celebration(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Here’s to all the lights that brought us home to one another!",
            NpcKind.Bram => "I had a speech. I seem to have used the paper for a pattern. To all of us!",
            NpcKind.Iri => "To the places we haven’t seen yet, and the people I want beside me!",
            NpcKind.Della => "Look at us. I wish I could keep a little of this day for winter.",
            NpcKind.Clara => "To all of us! Just for a moment, hold your cups where the light can reach them.",
            NpcKind.Kate => "Everyone here? Good. Then I’m taking the first dance.",
            NpcKind.Mara => "To the best table in the house! I’m quite serious. I’ve served them all.",
            NpcKind.Owen => "To a full house and a warm hearth! To every one of you!",
            NpcKind.Tess => "Here’s to second chances. I’ve grown my best gardens from those.",
            NpcKind.Ben => "To dry feet and good company! Well, we’ve managed the second part.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        public static string SharedExcursion(NpcKind kind) => kind switch
        {
            NpcKind.Nell => "Let’s stop here a minute. I want to remember how this looks before we head back.",
            NpcKind.Bram => "Good spot for a rest. Does anyone else find themselves looking at the stonework?",
            NpcKind.Iri => "Look at the bend down there! Our map’s about to get a little wider.",
            NpcKind.Della => "Stand still for a breath. You can hear the small things moving again.",
            NpcKind.Clara => "Look at that blue in the distance. How would you ever get it into glass?",
            NpcKind.Kate => "First one to spot the way back gets to lead us home.",
            NpcKind.Mara => "When I tell this story at the inn, you’re all going to sound very brave.",
            NpcKind.Owen => "Take in that view. I used to hurry right past places like this.",
            NpcKind.Tess => "See how the green follows the water? You can trace it all the way down.",
            NpcKind.Ben => "From here you can almost feel the turn of the river under your feet.",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }
}
