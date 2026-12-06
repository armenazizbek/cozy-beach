using System.Collections.Generic;
using System.Linq;

// Port of src/core/Mail.ts: letters that arrive at the camp post a little while after a lost item is returned. One warm thank-you
// from each owner, keyed by the id of the Lost & Found note it answers.

public class Letter
{
    /// <summary>the Lost & Found note this answers</summary>
    public string id;
    public string from, greeting, text, sign;
}

public static class Mail
{
    public static readonly Letter[] LETTERS = new Letter[]
    {
        new Letter
        {
            id = "q_compass",
            from = "Marta",
            greeting = "Dear friend,",
            text = "This morning I held the compass up to the window and the needle swung round and settled, just the way Grandpa always swore it would. He used to say it points home. Today it did, in every sense. I cannot tell you what it means to have it back. Come by the shoreline any evening and I will pour you the best tea of your life.",
            sign = "With all my thanks, Marta",
        },
        new Letter
        {
            id = "q_key",
            from = "Old Pim",
            greeting = "Dear treasure hunter,",
            text = "I have been walking the dunes for forty years and I never once dropped a thing, until the captain's key. I told myself it was gone for good. Then your note came back to me through the board and I sat down right there on the sand and laughed. It is heavy and ornate and it opens nothing I can find, but it is mine again, and so I owe you a drink.",
            sign = "Gratefully yours, Old Pim",
        },
        new Letter
        {
            id = "q_ruby",
            from = "Juno",
            greeting = "Dear kind digger,",
            text = "The ruby is back on my finger and I have checked it about twenty times since breakfast. I was clamming, I was laughing, and then it was just gone. I did not think I would feel it again, that small weight on my hand. You gave me back a very good day. I will think of you every time it catches the sun.",
            sign = "Warmly, Juno",
        },
        new Letter
        {
            id = "q_quarters",
            from = "The Collector",
            greeting = "My dear friend,",
            text = "Two shiny silver quarters, as promised, and not a scratch on them! They now sit in the jar on my shelf where they clink most beautifully whenever the door shuts. I am told I have an odd hobby. I say it is the quietest, happiest hobby there is. Thank you for taking it seriously.",
            sign = "Sincerely, The Collector",
        },
        new Letter
        {
            id = "q_watch",
            from = "Grandma Ines",
            greeting = "Dear child,",
            text = "It does not tick any more, but when I hold my father's watch to my ear I can still hear him. That is enough. I had made my peace with losing it, and then you found it. I am an old woman and I cried like a girl. Please come for lemon cake. I insist, and I am very hard to refuse.",
            sign = "With love, Grandma Ines",
        },
        new Letter
        {
            id = "q_pearls",
            from = "Celeste",
            greeting = "Dearest hunter of lost things,",
            text = "I counted them twice: every pearl is still on the string. Every one was a birthday present, and I know exactly which birthday goes with which. It feels like having a whole row of my years returned to me. Thank you for digging so patiently and for caring about something so small and so huge.",
            sign = "Yours with a happy heart, Celeste",
        },
        new Letter
        {
            id = "q_glasses",
            from = "Rico",
            greeting = "Hey legend,",
            text = "The lucky sunglasses are back on my face and the world is cool again. Okay, I could see fine without them. But I looked worse, and now I look incredible, and that matters to me more than I will admit in person. You are officially invited to anything I ever host. It will be small and there will be snacks.",
            sign = "Stay shiny, Rico",
        },
        new Letter
        {
            id = "q_harmonica",
            from = "Busker Bo",
            greeting = "Dear friend of the music,",
            text = "I played the harmonica at the pier last night and it still has that one wheezy, lovely note. A little crowd gathered, which has never happened to me before. I think the note was waiting for you to find it. If you hear a tune drifting down the beach one evening, it is for you.",
            sign = "Keep listening, Bo",
        },
        new Letter
        {
            id = "q_wedding",
            from = "Dana",
            greeting = "Dear angel with a brush,",
            text = "I told my husband straight away. He went quiet, then he cried, and then we both laughed until we had to sit down. The little diamond is back where it belongs and we have decided to renew our promises on the beach, by the water, exactly where it was lost. You are our guest of honour. Please say yes.",
            sign = "All our love, Dana",
        },
        new Letter
        {
            id = "q_boat",
            from = "Little Mo",
            greeting = "Dear Mister or Missus Digger,",
            text = "My boat came home!!! It still has the red sail and the brave captain did not even get wet. I have given the captain a medal made of a bottle cap because he did a very big adventure. Thank you for finding him. When I am big I will dig things too. Maybe a dinosaur.",
            sign = "Your friend, Mo (age 7)",
        },
        new Letter
        {
            id = "q_pennies",
            from = "The Jar Lady",
            greeting = "Dear generous soul,",
            text = "Three old copper pennies, worn smooth as pebbles, and the jar is finally full to the top. I put it on the windowsill and the morning light turns it into a jar of little suns. I wanted you to know that you made one ordinary woman very, very pleased. The kettle is always on.",
            sign = "Fondly, the Jar Lady",
        },
        new Letter
        {
            id = "q_doubloon",
            from = "Captain Brine",
            greeting = "Ahoy, ye lucky sea-dog!",
            text = "A real pirate doubloon, and it was lying under the very sand I have been staring at for years. I be not a man to say this lightly: ye have a nose for treasure. The coin sits on the mantel now, gleaming, and every time I look at it I hear the waves. Fair winds and a full moon to ye.",
            sign = "Yer friend, Captain Brine",
        },
        new Letter
        {
            id = "q_denarius",
            from = "Professor Plum",
            greeting = "My dear colleague,",
            text = "I do not use the word lightly, but this is a remarkable day. An emperor's face, worn soft by two thousand years, now rests on my desk. I have written four pages about it already and I am only on the second sentence. You have made my whole year, as I said you would. Come and see it any time. I shall make tea and pretend to be calm.",
            sign = "With deepest appreciation, Professor Plum",
        },
        // a castle asked for, some while after a lost belonging came home, and the thanks when it is built (CastleWishes)
        new Letter
        {
            id = "wish_mo",
            from = "Little Mo",
            greeting = "Dear treasure finder,",
            text = "Mum says you build sandcastles now. Can you build one with a moat ALL the way round and fill it with real sea water? My boat wants to sail round a castle. Please. It is very important.",
            sign = "From Mo (age 7)",
        },
        new Letter
        {
            id = "wish_mo_thanks",
            from = "Little Mo",
            greeting = "Dear treasure finder,",
            text = "I saw it! My boat went round and round and round. Mum says I can send you this mould. It makes shells. Also some coins from my piggy bank.",
            sign = "Your friend, Mo (age 7)",
        },
        new Letter
        {
            id = "wish_pim",
            from = "Old Pim",
            greeting = "Dear treasure hunter,",
            text = "When I was a boy we built towers three storeys high and put a roof on top, and nobody believed they would stand. Build me one like that, would you? Three high, with a roof or a spire to finish it.",
            sign = "Old Pim",
        },
        new Letter
        {
            id = "wish_pim_thanks",
            from = "Old Pim",
            greeting = "Dear treasure hunter,",
            text = "Three storeys and a roof! I walked past twice to be sure. Here is a spire mould I have kept in a drawer for sixty years, and a little something for your trouble.",
            sign = "Gratefully yours, Old Pim",
        },
        new Letter
        {
            id = "wish_brine",
            from = "Captain Brine",
            greeting = "Ahoy there,",
            text = "A castle is no castle without walls all round and a gate to let the crew in. Build me a proper ring o' walls with a gate, and I'll drink to it.",
            sign = "Captain Brine",
        },
        new Letter
        {
            id = "wish_brine_thanks",
            from = "Captain Brine",
            greeting = "Ahoy there,",
            text = "Walls all round and a gate to the sea! Ye've a builder's eye. Here's the mould of a little ship, so yer castle has a fleet, and coin for the crew.",
            sign = "Yer friend, Captain Brine",
        },
        new Letter
        {
            id = "wish_plum",
            from = "Professor Plum",
            greeting = "My dear colleague,",
            text = "The legions built their camps square, four walls at the least, each joined to the next. Would you build me a ring of four walls or more? I should like to see whether sand agrees with Rome.",
            sign = "Professor Plum",
        },
        new Letter
        {
            id = "wish_plum_thanks",
            from = "Professor Plum",
            greeting = "My dear colleague,",
            text = "Four walls, closed, as the legions would have had it. Splendid. Please accept this column mould, after the temples, and a small honorarium.",
            sign = "With deepest appreciation, Professor Plum",
        },
        new Letter
        {
            id = "wish_celeste",
            from = "Celeste",
            greeting = "Dear friend,",
            text = "My grandmother said a castle is only as good as its packing. Build one of six pieces or more, every one packed firm, and I will know she taught me right.",
            sign = "Celeste",
        },
        new Letter
        {
            id = "wish_celeste_thanks",
            from = "Celeste",
            greeting = "Dear friend,",
            text = "Every piece firm! Grandmother would have clapped. I am sending a starfish mould for the finishing touches, with my thanks.",
            sign = "Yours with a happy heart, Celeste",
        },
        new Letter
        {
            id = "wish_juno",
            from = "Juno",
            greeting = "Dear kind digger,",
            text = "Here is a silly one: build a castle down on the wet sand, where the sea can almost reach it, and see if it lasts a whole day. I always lost mine by lunchtime.",
            sign = "Juno",
        },
        new Letter
        {
            id = "wish_juno_thanks",
            from = "Juno",
            greeting = "Dear kind digger,",
            text = "A whole day on the wet sand! You beat the tide, which I never did. Pennants for your towers, so everyone can see who won.",
            sign = "Warmly, Juno",
        },
        new Letter
        {
            id = "wish_bo",
            from = "Busker Bo",
            greeting = "Hey there,",
            text = "I play best at sunset, and I would love a picture of a fine castle in that light to pin above my bed. Could you take one for me? A Fine ribbon at least, mind.",
            sign = "Bo",
        },
        new Letter
        {
            id = "wish_bo_thanks",
            from = "Busker Bo",
            greeting = "Hey there,",
            text = "The sunset, the castle, the long shadows: I have pinned it up already. A few coins from the hat, with my thanks.",
            sign = "Keep listening, Bo",
        },
        new Letter
        {
            id = "wish_ines",
            from = "Grandma Ines",
            greeting = "Dear child,",
            text = "When I was a girl we built castles in the rain, when nobody else was on the beach. Build one in the rain for me, four pieces at least, and think of me.",
            sign = "Grandma Ines",
        },
        new Letter
        {
            id = "wish_ines_thanks",
            from = "Grandma Ines",
            greeting = "Dear child,",
            text = "Built in the rain, the way we used to. You have made an old woman very happy. Here is something for the lemon cake fund.",
            sign = "With love, Grandma Ines",
        },
        // notes in bottles fished up from the pier (unity/FISHING_PLAN.md D): read in this order, one a bottle
        new Letter
        {
            id = "bottle_1",
            from = "A sailor, long ago",
            greeting = "To whoever finds this,",
            text = "We are three days becalmed and the cook has started singing. If this reaches a shore, know that the sea was very blue today and I was thinking of a beach with a pier on it, and of sitting at the end of it with a line in the water and nowhere to be.",
            sign = "A sailor who would rather be fishing",
        },
        new Letter
        {
            id = "bottle_2",
            from = "Ellie, aged nine",
            greeting = "Hello fish person!",
            text = "I am throwing this off the end of the pier. If you catch it, you caught the best fish in the sea, because it is a letter. My dad says there is a giant old fish that lives under here and nobody has ever landed it. I think it is just shy.",
            sign = "Love from Ellie",
        },
        new Letter
        {
            id = "bottle_3",
            from = "The lighthouse keeper",
            greeting = "Friend on the pier,",
            text = "I have watched your float from the lamp room more evenings than I can count. Cast where the fins show, ease off when they run, and you will want for nothing. And keep an eye on the dark water at the end of the pier. The Old One is still down there.",
            sign = "Yours, from the top of the light",
        },
        // once the last plastic bottle is gone from the water's edge: the mayor's thanks, and the notes that came with it
        new Letter
        {
            id = "beach_mayor",
            from = "Mayor Odile Marsh",
            greeting = "Dear friend of the shore,",
            text = "Word travels fast in a small town, and this week the word was bottles: every last one gone from the water's edge, carried up the beach by hand and into the bin at your camp. The children noticed first, then the fishermen, then the gulls, who are very put out. On behalf of the whole town, thank you. A few people pressed notes into my hands when they heard I was writing to you; they are tucked in behind this one. The beach has never looked better, and we all know whom to thank.",
            sign = "With the town's gratitude, Mayor Odile Marsh",
        },
        new Letter
        {
            id = "beach_note_ellie",
            from = "Ellie, aged nine",
            greeting = "Dear beach cleaner!",
            text = "I walked the whole beach with my dad and we did not find ONE bottle. I checked behind every rock. Dad says you did it all by yourself. I drew you a crab saying thank you, but the mayor said it would not fit in the envelope, so please imagine a very happy crab.",
            sign = "Love from Ellie",
        },
        new Letter
        {
            id = "beach_note_pim",
            from = "Old Pim",
            greeting = "Dear treasure hunter,",
            text = "Forty years I have walked these dunes, and forty years I have stepped over other people's bottles, grumbling. This morning I walked the whole shore and had nothing to grumble about. It was very strange. I may have to take up a new hobby.",
            sign = "Gratefully yours, Old Pim",
        },
        new Letter
        {
            id = "beach_note_bo",
            from = "Busker Bo",
            greeting = "Hey there,",
            text = "I have written a little song about the clean beach. It is mostly whistling, with one verse about a detergent bottle that I am rather proud of. Come down to the pier at sunset and I will play it for you.",
            sign = "Keep listening, Bo",
        },
    };

    /// <summary>the mayor's thanks for a beach with no bottles left on it, and the notes that came in the same envelope</summary>
    public static readonly string[] BEACH_LETTERS = { "beach_mayor", "beach_note_ellie", "beach_note_pim", "beach_note_bo" };

    /// <summary>the letters found in bottles, in the order they come up</summary>
    public static readonly string[] BOTTLE_LETTERS = { "bottle_1", "bottle_2", "bottle_3" };

    public static readonly Dictionary<string, Letter> LETTER_BY_ID = LETTERS.ToDictionary(l => l.id);
}
