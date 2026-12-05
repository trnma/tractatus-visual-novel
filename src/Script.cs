using System.Collections.Generic;

namespace TractatusVN
{
    /// <summary>
    /// Anton's remarks. These are original lines written for the game; every
    /// proposition itself is shown in the 1922 Ogden translation, unaltered.
    /// Format: "Expr|text".
    /// </summary>
    static class Script
    {
        public static readonly string[] Intro = {
            "Neutral|Someone left this on the desk. Tractatus Logico-Philosophicus. A thin book for a name like that.",
            "Think|Seven sentences, numbered 1 to 7. Every other sentence is a remark on one of them. 1.1 comments on 1, 1.11 comments on 1.1.",
            "Smile|So it's not a story. It's a tree. I can go down a branch, step over it, or turn back.",
        };

        public static readonly string[] AfterPreface = {
            "Serious|He gives the ending away in the preface. Whereof one cannot speak, thereof one must be silent.",
            "Neutral|Then let's see what can be spoken.",
        };

        public static readonly string[] LadderIntro = {
            "Serious|He's telling me what this whole book was. A ladder. Every sentence I climbed was a rung, and in the end none of them make sense.",
        };

        public static readonly string[] LadderHold = {
            "Sad|I try to hold on to it. There's nothing to hold. It was only ever words.",
        };

        public static string[] LadderThrown(float fraction)
        {
            string first;
            if (fraction >= 0.9f) first = "Smile|I climbed every rung. And now I don't need any of them.";
            else if (fraction >= 0.4f) first = "Neutral|I skipped some of the rungs. It doesn't seem to matter. The ladder is gone either way.";
            else first = "Think|I barely touched the ladder. Maybe that's allowed. Maybe nobody climbs all of it.";
            return new[] { first, "Closed|The world looks the same. But I think I see it rightly now." };
        }

        public static readonly Dictionary<string, string[]> After = new Dictionary<string, string[]>
        {
            { "1", new[] { "Think|Everything that is the case. Not everything that exists. Everything that is the case." } },
            { "1.1", new[] { "Puzzled|Facts, not things. So the lamp on this desk isn't the world. That the lamp is on the desk, that is." } },
            { "1.13", new[] { "Think|Logical space. I picture a huge dark room where every possible fact has a place, and only some of the places are lit." } },
            { "1.21", new[] { "Neutral|Any single fact can change and the rest stays exactly as it was. Nothing in the world leans on anything else." } },
            { "2", new[] { "Neutral|Atomic facts. The smallest things that can be true or false." } },
            { "2.021", new[] { "Think|Objects are the part that stays fixed. If nothing stayed put, nothing could be pictured, and nothing could be true." } },
            { "2.0271", new[] { "Neutral|The objects stay. Only their arrangement changes. Then that's all change ever is." } },
            { "2.03", new[] { "Smile|Like links of a chain. Nothing glues them together. They just hang in one another." } },
            { "2.1", new[] { "Smile|We make pictures of facts. That's what I'm doing right now, reading this." } },
            { "2.172", new[] { "Puzzled|A picture can't picture its own form. It can only show it. I'll remember that word: show." } },
            { "2.225", new[] { "Serious|No picture is true just by being a picture. You have to hold it up against the world." } },
            { "3", new[] { "Neutral|A thought is a picture too. A logical one." } },
            { "3.03", new[] { "Think|We can't think anything illogical. Then the world can't be illogical either. Only our talk about it can." } },
            { "3.203", new[] { "Neutral|A name stands for an object. Names are where language touches the world." } },
            { "3.333", new[] { "Smile|So Russell's paradox just disappears. It was never a deep problem, only a badly written sign." } },
            { "4", new[] { "Neutral|A thought with sense, put into signs, is a proposition." } },
            { "4.002", new[] { "Think|Language is a disguise. You can't tell the shape of the body from the clothes." } },
            { "4.003", new[] { "Puzzled|Most of philosophy isn't false, he says. It's nonsense. That's harsher." } },
            { "4.0312", new[] { "Think|'And' and 'not' don't name anything. There's no little object in the world called 'not'." } },
            { "4.112", new[] { "Smile|Philosophy is an activity, not a theory. Not a shelf of answers. More like sweeping the floor." } },
            { "4.1212", new[] { "Serious|What can be shown cannot be said. That's the second time. It must matter." } },
            { "4.31", new[] { "Neutral|A truth table. Every way the facts could fall, one row each." } },
            { "4.461", new[] { "Think|A tautology says nothing because it rules nothing out. A contradiction says nothing because it rules everything out." } },
            { "5", new[] { "Neutral|Every proposition is built from elementary ones by truth-functions. That's the whole machine." } },
            { "5.101", new[] { "Think|Sixteen. That's every way two propositions can be combined. Sixteen and no more." } },
            { "5.473", new[] { "Smile|Logic must take care of itself. I like that. It doesn't need us." } },
            { "5.6", new[] { "Serious|The limits of my language mean the limits of my world." } },
            { "5.632", new[] { "Think|The subject isn't in the world. It's the edge of it." } },
            { "5.633", new[] { "Think|Like the eye. It sees everything in the field of sight except itself." } },
            { "6", new[] { "Puzzled|Every possible proposition, in one bracket. Is that all a sentence is?" } },
            { "6.1", new[] { "Neutral|The propositions of logic are tautologies. They say nothing." } },
            { "6.13", new[] { "Think|Logic isn't a theory. It's a mirror image of the world." } },
            { "6.241", new[] { "Smile|Two times two is four, proved with a row of omegas. It took him two lines." } },
            { "6.371", new[] { "Think|We stop at the laws of nature the way people used to stop at God and Fate. We just hide it better." } },
            { "6.373", new[] { "Serious|The world is independent of my will. Then what are all these choices I've been making?" } },
            { "6.374", new[] { "Sad|Even if everything I wished came true, that would only be luck. Wanting and getting aren't logically connected." } },
            { "6.41", new[] { "Serious|The sense of the world must lie outside it. Inside, everything just is how it is." } },
            { "6.421", new[] { "Neutral|Ethics can't be put into words. Not because it's unimportant. The opposite, I think." } },
            { "6.43", new[] { "Smile|The happy man and the unhappy man live among the same facts. But it isn't the same world." } },
            { "6.4311", new[] { "Closed|Death is not an event in life. We don't live through it." } },
            { "6.44", new[] { "Closed|Not how the world is. That it is." } },
            { "6.5", new[] { "Neutral|If a question can be asked at all, it can be answered. So the riddle doesn't exist." } },
            { "6.52", new[] { "Sad|And when every scientific question is answered, the problems of life haven't been touched." } },
            { "6.521", new[] { "Think|Maybe that's why people who finally see the meaning of life can't say what it is." } },
            { "6.522", new[] { "Closed|There is the inexpressible. It shows itself." } },
            { "6.53", new[] { "Puzzled|Say only what can be said. He hasn't followed that method once in this whole book. I think he knows." } },
        };
    }
}
