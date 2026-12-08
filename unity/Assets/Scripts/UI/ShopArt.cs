using System;
using System.Collections.Generic;

/// <summary>
/// Little pictures of what the camp sells, for the Upgrades and Luxury pages, so the player can see what they are buying.
/// Each one is drawn on a 64 by 64 grid in the colours of the thing in the game.
/// </summary>
public static class ShopArt
{
    private const string OPEN = "<svg viewBox='0 0 64 64' width='60px' height='60px'>";

    // the detector of the hotbar, drawn twice as big; `shaft`, `box` and `ring` are its colours
    private static string detector(string shaft, string box, string ring, string screen, string extra = "") =>
        "<g transform='scale(2)'>" +
        $"<ellipse cx='9.5' cy='25.5' rx='7.5' ry='3.6' fill='#1f2124' stroke='{ring}' stroke-width='1.8'/>" +
        "<circle cx='9.5' cy='25.5' r='2.1' fill='#3a4048'/>" +
        $"<path d='M9.5 25L21 11.5L23.5 5.5L27.5 7' fill='none' stroke='{shaft}' stroke-width='2.4' stroke-linecap='round' stroke-linejoin='round'/>" +
        "<path d='M25.5 3.5C28.5 3.8 30 6.2 29.2 9' fill='none' stroke='#1f2124' stroke-width='2.6' stroke-linecap='round'/>" +
        "<path d='M21.8 10.5L23.2 6.8' stroke='#1f2124' stroke-width='4' stroke-linecap='round'/>" +
        $"<path d='M14.2 19.5L15.8 17.6' stroke='{ring}' stroke-width='3.2' stroke-linecap='round'/>" +
        $"<g transform='translate(18.8 13.8) rotate(-49)'><rect x='-3.4' y='-3.2' width='6.8' height='5.2' rx='1.2' fill='{box}' stroke='#1f2124' stroke-width='1'/>" +
        $"<rect x='-2' y='-2' width='4' height='2.4' rx='0.4' fill='{screen}'/></g>" + extra + "</g>";

    private static string trowel(string blade, string edge, string grip) =>
        "<g transform='scale(2)'>" +
        $"<path d='M3 29C2 20 7 13 14 11L21 18C19 25 12 30 3 29Z' fill='{blade}' stroke='{edge}' stroke-width='1.4' stroke-linejoin='round'/>" +
        $"<path d='M4.5 27.5L16 16' stroke='{edge}' stroke-width='1.4' stroke-linecap='round'/>" +
        $"<path d='M16 16L22 10' stroke='{edge}' stroke-width='2.6'/>" +
        $"<path d='M21 11L23 9' stroke='{blade}' stroke-width='5'/>" +
        $"<path d='M23.5 8.5L28.5 3.5' stroke='{grip}' stroke-width='5.4' stroke-linecap='round'/></g>";

    private static string bone(string fill, string edge) =>
        $"<g fill='{fill}' stroke='{edge}' stroke-width='2' stroke-linejoin='round'>" +
        "<path d='M17 37L37 17C35 13 37 8 41.5 8C45 8 46.5 11 46 13.5C49 13 52 15 52 18.5C52 23 47 25 43.5 23.5L23.5 43.5C25 47 23 52 18.5 52C15 52 13 49 13.5 46C11 46.5 8 45 8 41.5C8 37 13 35 17 37Z'/></g>" +
        $"<path d='M22 39L39 22' stroke='{edge}' stroke-width='1.4' opacity='0.35'/>";

    private static string cart(string paint, string seat, string roof) =>
        // the frame and the roof on its posts
        $"<path d='M14 14H50' stroke='{roof}' stroke-width='5' stroke-linecap='round'/>" +
        "<path d='M18 16L17 34M46 16L48 34' stroke='#3a3f45' stroke-width='2.4' stroke-linecap='round'/>" +
        // the body, the seat, the wheels
        $"<path d='M6 44C6 37 9 34 14 34H44L52 30C56 30 58 33 58 37V44C58 46 57 47 55 47H9C7 47 6 46 6 44Z' fill='{paint}' stroke='#5a4a2a' stroke-width='1.6' stroke-linejoin='round'/>" +
        $"<path d='M20 34V25C20 23 21 22 23 22H31C33 22 34 23 34 25V34Z' fill='{seat}' stroke='#6b5a3c' stroke-width='1.4'/>" +
        $"<rect x='18' y='31' width='20' height='4' rx='1.5' fill='{seat}' stroke='#6b5a3c' stroke-width='1.2'/>" +
        "<path d='M46 30L42 22' stroke='#2b2f35' stroke-width='2' stroke-linecap='round'/><ellipse cx='41.5' cy='21.5' rx='3' ry='1.4' fill='#2b2f35'/>" +
        "<circle cx='17' cy='48' r='6' fill='#22252a'/><circle cx='17' cy='48' r='2.6' fill='#c9ced4'/>" +
        "<circle cx='48' cy='48' r='6' fill='#22252a'/><circle cx='48' cy='48' r='2.6' fill='#c9ced4'/>";

    private static string boat(string hull, string stripe, string rail, string extra = "") =>
        "<path d='M4 50C14 47 22 53 32 50C42 47 50 53 60 50' fill='none' stroke='#5b9fd0' stroke-width='2.4' stroke-linecap='round'/>" +
        $"<path d='M5 33H59L53 46C52 47.5 50.5 48 49 48H15C13 48 12 47.5 11 46Z' fill='{hull}' stroke='#3c4650' stroke-width='1.6' stroke-linejoin='round'/>" +
        $"<path d='M7 37H57' stroke='{stripe}' stroke-width='3.6'/>" +
        $"<path d='M5 33H59' stroke='{rail}' stroke-width='2.4' stroke-linecap='round'/>" +
        // the little wheelhouse and its windscreen
        "<path d='M20 33V22C20 20.5 21 19.5 22.5 19.5H38L43 33Z' fill='#f2eee4' stroke='#3c4650' stroke-width='1.5' stroke-linejoin='round'/>" +
        "<path d='M24 22.5H36.5L39.5 29H24Z' fill='#6ea9cf'/>" +
        "<path d='M30 19.5V12' stroke='#3c4650' stroke-width='1.6'/><circle cx='30' cy='11' r='1.6' fill='#d94b3e'/>" + extra;

    private static readonly Dictionary<string, string> ART = new Dictionary<string, string>
    {
        // ---------------------------------------------------------------- the detectors
        ["detector_1"] = detector("#9a6a44", "#6d5141", "#a0703f", "#7d8a5a",
            "<circle cx='19' cy='14' r='0.9' fill='#b8743a'/><circle cx='12.5' cy='21.5' r='0.8' fill='#b8743a'/><circle cx='16.6' cy='16.8' r='0.6' fill='#7a4a28'/>"),
        ["detector_2"] = detector("#9aa3ad", "#3a4048", "#e6b422", "#39ff88",
            "<ellipse cx='9.5' cy='25.5' rx='5' ry='2.2' fill='none' stroke='#e6b422' stroke-width='0.9'/>"),
        ["detector_3"] = detector("#c9ced4", "#2a3340", "#38b6e8", "#ff7a3a",
            "<path d='M2 30.5C6 28.8 13 28.8 17 30.5' fill='none' stroke='#ff9a52' stroke-width='1.1' stroke-linecap='round' opacity='0.85'/>" +
            "<path d='M4.5 31.6C7 30.6 12 30.6 14.5 31.6' fill='none' stroke='#ffd25a' stroke-width='0.9' stroke-linecap='round' opacity='0.85'/>"),
        ["gold_detector"] = detector("#f0c24a", "#d8a830", "#f0c24a", "#39ff88",
            "<path d='M24 3L24.6 4.4L26 5L24.6 5.6L24 7L23.4 5.6L22 5L23.4 4.4Z' fill='#fff6c8'/><path d='M5 18L5.4 19L6.4 19.4L5.4 19.8L5 20.8L4.6 19.8L3.6 19.4L4.6 19Z' fill='#fff6c8'/>"),

        // ---------------------------------------------------------------- the digging tools
        ["digging_1"] = trowel("#c9cfd6", "#5f6771", "#e0732f"),
        ["digging_2"] =
            "<g transform='scale(2)'><path d='M3 18L19 11L25 21C21 30 8 31 3 25Z' fill='#dfe4ea' stroke='#5f6771' stroke-width='1.4' stroke-linejoin='round'/>" +
            "<g fill='#5f6771'><circle cx='9' cy='21' r='1.3'/><circle cx='14' cy='19' r='1.3'/><circle cx='12' cy='25' r='1.3'/><circle cx='18' cy='23' r='1.3'/><circle cx='7' cy='26' r='1.1'/></g>" +
            "<path d='M19 13L22 9' stroke='#9aa3ad' stroke-width='2.6'/><path d='M22 9L28 3.5' stroke='#1f2124' stroke-width='5.4' stroke-linecap='round'/></g>",
        ["digging_3"] =
            "<g transform='scale(2)'><path d='M5 17L13 14L19 20C18 28 10 31 5 29C3 25 3 20 5 17Z' fill='#c9cfd6' stroke='#5f6771' stroke-width='1.4' stroke-linejoin='round'/>" +
            "<path d='M12 19L25 6' stroke='#9aa3ad' stroke-width='2.6' stroke-linecap='round'/><path d='M22 9L26.5 4.5' stroke='#1f2124' stroke-width='4.4' stroke-linecap='round'/>" +
            "<path d='M23.5 3L29 8.5' stroke='#1f2124' stroke-width='3.4' stroke-linecap='round'/></g>",
        ["gold_trowel"] =
            trowel("#f0c24a", "#a8801e", "#4a2e1c") +
            "<path d='M14 36L15 38.4L17.4 39.4L15 40.4L14 42.8L13 40.4L10.6 39.4L13 38.4Z' fill='#fff6c8'/>",

        // ---------------------------------------------------------------- the cleaning tools
        ["cleaning_1"] =
            // an old toothbrush, its bristles splayed with use
            "<g transform='rotate(-35 32 32)'><rect x='4' y='29' width='44' height='7' rx='3.5' fill='#4fa3d9' stroke='#2b6e98' stroke-width='1.4'/>" +
            "<rect x='10' y='31' width='14' height='3' rx='1.5' fill='#bfe3f7' opacity='0.8'/>" +
            "<rect x='45' y='28' width='15' height='9' rx='3' fill='#4fa3d9' stroke='#2b6e98' stroke-width='1.4'/>" +
            "<g stroke='#f4f1e8' stroke-width='2.2' stroke-linecap='round'><path d='M47 28L45 19'/><path d='M50.5 28L50 18'/><path d='M54 28L55 18.5'/><path d='M57.5 28L60 20'/></g>" +
            "<g stroke='#cfc8b6' stroke-width='1.2' stroke-linecap='round'><path d='M48.7 28L47.6 20'/><path d='M52.2 28L52.4 19'/><path d='M55.8 28L57.6 19.5'/></g></g>",
        ["cleaning_2"] =
            // a wooden brush with a brass band and dark horsehair
            "<g transform='rotate(-35 32 32)'><path d='M4 28H34C36 28 37 29.5 37 32.5C37 35.5 36 37 34 37H4C2.5 37 2 35.5 2 32.5C2 29.5 2.5 28 4 28Z' fill='#a86b3c' stroke='#6b3f1f' stroke-width='1.4'/>" +
            "<path d='M7 31H30' stroke='#c98b55' stroke-width='1.4' stroke-linecap='round'/><circle cx='6.5' cy='32.5' r='1.6' fill='#6b3f1f'/>" +
            "<rect x='35' y='26' width='8' height='13' rx='1.5' fill='#d9ab45' stroke='#8f6a1f' stroke-width='1.4'/><path d='M37.5 27V38' stroke='#f3d58a' stroke-width='1.2'/>" +
            "<path d='M43 25H58C60 25 61 26 61 27.5V37.5C61 39 60 40 58 40H43Z' fill='#3b2d24' stroke='#22180f' stroke-width='1.4'/>" +
            "<g stroke='#5e4a3c' stroke-width='1' stroke-linecap='round'><path d='M46 27V38'/><path d='M50 27V38'/><path d='M54 27V38'/><path d='M58 27.5V37.5'/></g></g>",
        ["cleaning_3"] =
            // a steel bath of water with bubbles, and its dial
            "<path d='M8 24H56V50C56 53 54 55 51 55H13C10 55 8 53 8 50Z' fill='#c9ced4' stroke='#5f6771' stroke-width='1.6' stroke-linejoin='round'/>" +
            "<path d='M12 28H52V40H12Z' fill='#6fb6dc'/><path d='M12 28H52' stroke='#bfe6f7' stroke-width='1.6'/>" +
            "<g fill='none' stroke='#e9f7ff' stroke-width='1.2'><circle cx='20' cy='34' r='2'/><circle cx='26' cy='31.5' r='1.3'/><circle cx='33' cy='35' r='2.4'/><circle cx='41' cy='32' r='1.6'/><circle cx='46' cy='36' r='1.2'/></g>" +
            "<g fill='none' stroke='#bfe6f7' stroke-width='1.4' stroke-linecap='round'><path d='M22 22C22 19 24 19 24 16'/><path d='M32 21C32 18 34 18 34 15'/><path d='M42 22C42 19 44 19 44 16'/></g>" +
            "<rect x='12' y='43' width='16' height='8' rx='1.5' fill='#2b3036'/><rect x='14' y='45' width='9' height='4' rx='0.6' fill='#39ff88'/>" +
            "<circle cx='44' cy='47' r='4.2' fill='#3a4048' stroke='#1f2124' stroke-width='1'/><path d='M44 47L46.4 44.6' stroke='#e6b422' stroke-width='1.6' stroke-linecap='round'/>" +
            "<rect x='6' y='22' width='52' height='4' rx='1.5' fill='#9aa3ad' stroke='#5f6771' stroke-width='1.2'/>",

        // ---------------------------------------------------------------- the thermos and gear
        ["gear_1"] =
            // a speckled blue enamel mug of coffee
            "<g fill='none' stroke='#d6ccbd' stroke-width='1.8' stroke-linecap='round'><path d='M24 18C24 14 27 14 27 10'/><path d='M32 17C32 13 35 13 35 9'/></g>" +
            "<path d='M44 30H48C52 30 54 33 54 37C54 41 52 44 48 44H44' fill='none' stroke='#3c6fa0' stroke-width='4'/>" +
            "<path d='M14 22H46V48C46 51 44 53 41 53H19C16 53 14 51 14 48Z' fill='#4a82b8' stroke='#2d567f' stroke-width='1.6'/>" +
            "<ellipse cx='30' cy='22' rx='16' ry='3.2' fill='#5a3a24' stroke='#e8e2d6' stroke-width='2'/>" +
            "<g fill='#e8e2d6'><circle cx='20' cy='32' r='1'/><circle cx='29' cy='38' r='0.9'/><circle cx='38' cy='30' r='1.1'/><circle cx='24' cy='45' r='0.9'/><circle cx='40' cy='44' r='1'/><circle cx='34' cy='49' r='0.8'/></g>" +
            "<path d='M14 50C14 52 16 53 19 53H41C44 53 46 52 46 50' fill='none' stroke='#e8e2d6' stroke-width='1.6'/>",
        ["gear_2"] =
            // a tall green thermos, its cup-lid off and steaming with chai
            "<rect x='13' y='12' width='22' height='46' rx='5' fill='#3f7f5e' stroke='#23513a' stroke-width='1.6'/>" +
            "<rect x='13' y='20' width='22' height='4' fill='#2b5c43'/><rect x='13' y='46' width='22' height='4' fill='#2b5c43'/>" +
            "<rect x='16' y='26' width='4' height='18' rx='2' fill='#7fb89a' opacity='0.6'/>" +
            "<rect x='16' y='7' width='16' height='7' rx='2' fill='#c9ced4' stroke='#5f6771' stroke-width='1.4'/>" +
            "<path d='M39 38H55L53 54C53 55.5 52 56 50.5 56H43.5C42 56 41 55.5 41 54Z' fill='#3f7f5e' stroke='#23513a' stroke-width='1.6' stroke-linejoin='round'/>" +
            "<ellipse cx='47' cy='38' rx='8' ry='2' fill='#b5753f' stroke='#23513a' stroke-width='1.2'/>" +
            "<g fill='none' stroke='#d6ccbd' stroke-width='1.6' stroke-linecap='round'><path d='M44 33C44 30 46 30 46 27'/><path d='M50 33C50 30 52 30 52 27'/></g>",
        ["gear_3"] =
            // a polished brass flask
            "<path d='M20 18H44C48 18 51 21 51 25V51C51 54 48 57 45 57H19C16 57 13 54 13 51V25C13 21 16 18 20 18Z' fill='#d9ab45' stroke='#8f6a1f' stroke-width='1.6'/>" +
            "<path d='M18 24C18 22 19 21.5 21 21.5H27' fill='none' stroke='#f6dc92' stroke-width='2.4' stroke-linecap='round'/>" +
            "<rect x='18' y='30' width='4' height='20' rx='2' fill='#f3d58a' opacity='0.7'/>" +
            "<rect x='22' y='32' width='20' height='13' rx='2' fill='#b98a2c' stroke='#8f6a1f' stroke-width='1.2'/>" +
            "<path d='M27 38.5H37M32 34.5V42.5' stroke='#f6dc92' stroke-width='1.4' stroke-linecap='round'/>" +
            "<rect x='26' y='12' width='12' height='7' rx='1.4' fill='#b98a2c' stroke='#8f6a1f' stroke-width='1.4'/>" +
            "<rect x='24' y='7' width='16' height='6' rx='2' fill='#3a2a1c' stroke='#1f160e' stroke-width='1.2'/>",

        // ---------------------------------------------------------------- shop extras
        ["cart_key"] =
            "<circle cx='18' cy='20' r='9' fill='none' stroke='#9aa3ad' stroke-width='2.6'/>" +
            "<circle cx='17' cy='38' r='9' fill='#f4f1e8' stroke='#b9b2a2' stroke-width='1.4'/>" +
            "<g fill='#d8d1c0'><circle cx='14' cy='35' r='1.2'/><circle cx='19' cy='34' r='1.2'/><circle cx='21' cy='39' r='1.2'/><circle cx='15' cy='40' r='1.2'/><circle cx='18' cy='43' r='1.1'/><circle cx='12.5' cy='38.5' r='1'/></g>" +
            "<path d='M17 29V29.5' stroke='#9aa3ad' stroke-width='2'/>" +
            "<g transform='rotate(35 34 22)'><rect x='22' y='14' width='15' height='16' rx='5' fill='#2b2f35' stroke='#15181a' stroke-width='1.4'/>" +
            "<circle cx='27' cy='22' r='2.2' fill='#9aa3ad'/>" +
            "<path d='M37 19H58V25H55V28H52V25H49V29H46V25H37Z' fill='#d6dbe0' stroke='#7c858f' stroke-width='1.2' stroke-linejoin='round'/></g>",
        ["boat_key"] =
            "<circle cx='18' cy='20' r='9' fill='none' stroke='#9aa3ad' stroke-width='2.6'/>" +
            // an orange float on the ring, so it does not sink
            "<rect x='9' y='31' width='16' height='24' rx='8' fill='#f08a2c' stroke='#a8561a' stroke-width='1.6'/>" +
            "<path d='M9.6 39H24.4M9.6 47H24.4' stroke='#f4f1e8' stroke-width='3'/>" +
            "<path d='M17 29V31.5' stroke='#9aa3ad' stroke-width='2'/>" +
            "<g transform='rotate(35 34 22)'><rect x='22' y='14' width='15' height='16' rx='5' fill='#1f4f7a' stroke='#123150' stroke-width='1.4'/>" +
            "<circle cx='27' cy='22' r='2.2' fill='#9aa3ad'/>" +
            "<path d='M37 19H58V25H55V28H52V25H49V29H46V25H37Z' fill='#d9ab45' stroke='#8f6a1f' stroke-width='1.2' stroke-linejoin='round'/></g>",
        ["bow"] =
            "<path d='M18 6C34 12 42 22 42 32C42 42 34 52 18 58' fill='none' stroke='#7a4a26' stroke-width='4.4' stroke-linecap='round'/>" +
            "<path d='M18 6C34 12 42 22 42 32C42 42 34 52 18 58' fill='none' stroke='#b07a44' stroke-width='1.4' stroke-linecap='round'/>" +
            "<path d='M40 27V37' stroke='#2b2f35' stroke-width='5.4' stroke-linecap='round'/>" +
            "<path d='M18.5 7L18.5 57' stroke='#eae4d6' stroke-width='1.2'/>" +
            "<path d='M8 32H56' stroke='#a8865a' stroke-width='2'/><path d='M56 32L50 28.5V35.5Z' fill='#9aa3ad' stroke='#5f6771' stroke-width='1'/>" +
            "<path d='M8 32L4 28M8 32L4 36M12 32L8 28M12 32L8 36' stroke='#d94b3e' stroke-width='2' stroke-linecap='round'/>",
        ["flags"] =
            "<g stroke='#6b5a3c' stroke-width='2' stroke-linecap='round'><path d='M14 16V56'/><path d='M32 10V56'/><path d='M50 18V56'/></g>" +
            "<path d='M15 16L29 21L15 26Z' fill='#e0503c' stroke='#9a2f1f' stroke-width='1.2' stroke-linejoin='round'/>" +
            "<path d='M33 10L47 15L33 20Z' fill='#f2c230' stroke='#a07d1f' stroke-width='1.2' stroke-linejoin='round'/>" +
            "<path d='M51 18L63 22.5L51 27Z' fill='#3e8fd6' stroke='#225c91' stroke-width='1.2' stroke-linejoin='round'/>" +
            "<ellipse cx='32' cy='56' rx='26' ry='3' fill='#d9c08a' opacity='0.7'/>",
        ["bucket"] =
            // a red bucket and a yellow spade
            "<path d='M12 26L40 26' stroke='#6b6f75' stroke-width='1.6'/>" +
            "<path d='M12 26C12 12 40 12 40 26' fill='none' stroke='#8a9096' stroke-width='2'/>" +
            "<path d='M10 26H42L38 56C37.8 57.5 36.8 58 35 58H17C15.2 58 14.2 57.5 14 56Z' fill='#e0503c' stroke='#9a2f1f' stroke-width='1.6' stroke-linejoin='round'/>" +
            "<ellipse cx='26' cy='26' rx='16' ry='3.4' fill='#d9c08a' stroke='#9a2f1f' stroke-width='1.6'/>" +
            "<path d='M13 34H39' stroke='#f08a76' stroke-width='2.4'/>" +
            "<path d='M52 8V38' stroke='#e6a91e' stroke-width='3.4' stroke-linecap='round'/><rect x='47' y='5' width='10' height='5' rx='2.5' fill='#e6a91e'/>" +
            "<path d='M45 38H59L57 50C56 54 54 56 52 56C50 56 48 54 47 50Z' fill='#f2c230' stroke='#a07d1f' stroke-width='1.6' stroke-linejoin='round'/>",
        ["mould_square"] =
            "<path d='M6 18H28L26 44H8Z' fill='#e0503c' stroke='#9a2f1f' stroke-width='1.6' stroke-linejoin='round'/><path d='M7 24H27' stroke='#f08a76' stroke-width='2.2'/><path d='M34 56V30H38V26H43V30H47V26H52V30H56V26H60V56Z' fill='#e3c98f' stroke='#9c7a45' stroke-width='1.6' stroke-linejoin='round'/><rect x='44' y='42' width='6' height='9' rx='3' fill='#5a4632'/><ellipse cx='47' cy='57' rx='16' ry='2.6' fill='#d9c08a' opacity='0.7'/>",
        ["mould_turret"] =
            "<path d='M17 8L28 40H6Z' fill='#e0503c' stroke='#9a2f1f' stroke-width='1.6' stroke-linejoin='round'/><path d='M10 30H24' stroke='#f08a76' stroke-width='2.2'/><path d='M38 56V36H56V56Z' fill='#e3c98f' stroke='#9c7a45' stroke-width='1.6' stroke-linejoin='round'/><path d='M35 37L47 14L59 37Z' fill='#e3c98f' stroke='#9c7a45' stroke-width='1.6' stroke-linejoin='round'/><ellipse cx='47' cy='57' rx='14' ry='2.6' fill='#d9c08a' opacity='0.7'/>",
        ["mould_pennant"] =
            "<path d='M10 12V40M20 16V40' stroke='#6b5a3c' stroke-width='2' stroke-linecap='round'/><path d='M11 12L19 15L11 18Z' fill='#e0503c'/><path d='M21 16L29 19L21 22Z' fill='#3e8fd6'/><path d='M36 56V30H40V26H45V30H49V26H54V30H58V56Z' fill='#e3c98f' stroke='#9c7a45' stroke-width='1.6' stroke-linejoin='round'/><path d='M47 26V8' stroke='#6b5a3c' stroke-width='1.8' stroke-linecap='round'/><path d='M48 8L58 11.5L48 15Z' fill='#f2c230' stroke='#a07d1f' stroke-width='1'/><ellipse cx='47' cy='57' rx='14' ry='2.6' fill='#d9c08a' opacity='0.7'/>",
        ["mould_gate"] =
            // a little wooden gate mould, and a sand wall with a dark arched gateway cut through it
            "<path d='M6 20H26V46H6Z' fill='#e0503c' stroke='#9a2f1f' stroke-width='1.6' stroke-linejoin='round'/><path d='M12 46V36C12 30 20 30 20 36V46Z' fill='#9a2f1f'/><path d='M7 26H25' stroke='#f08a76' stroke-width='2.2'/>" +
            "<path d='M30 56V34H34V30H39V34H44V30H49V34H54V30H59V34H62V56Z' fill='#e3c98f' stroke='#9c7a45' stroke-width='1.6' stroke-linejoin='round'/>" +
            "<path d='M41 56V46C41 40 51 40 51 46V56Z' fill='#5a4632'/><ellipse cx='46' cy='57' rx='18' ry='2.6' fill='#d9c08a' opacity='0.7'/>",
        ["mould_classic"] =
            "<path d='M4 22H24L22 44H6Z' fill='#2fa8a0' stroke='#1d6f69' stroke-width='1.6' stroke-linejoin='round'/><path d='M5 28H23' stroke='#7fd3cc' stroke-width='2.2'/><path d='M28 56V38H32V34H36V38H56V34H60V38H62V56Z' fill='#e3c98f' stroke='#9c7a45' stroke-width='1.6' stroke-linejoin='round'/><path d='M38 38V24H42V20H46V24H50V38Z' fill='#e3c98f' stroke='#9c7a45' stroke-width='1.6' stroke-linejoin='round'/><path d='M44 20V8' stroke='#6b5a3c' stroke-width='1.6'/><path d='M45 8L53 11L45 14Z' fill='#e0503c'/><path d='M42 56V49C42 46 48 46 48 49V56Z' fill='#5a4632'/><ellipse cx='45' cy='57' rx='18' ry='2.6' fill='#d9c08a' opacity='0.7'/>",
        ["ribbon_sandy"] =
            "<path d='M24 34L16 60L24 55L29 61L32 38Z' fill='#c9ab72' stroke='#3a2a1a' stroke-width='1' stroke-linejoin='round'/><path d='M40 34L48 60L40 55L35 61L32 38Z' fill='#c9ab72' stroke='#3a2a1a' stroke-width='1' stroke-linejoin='round'/><circle cx='32' cy='24' r='17' fill='#d9c08a' stroke='#3a2a1a' stroke-width='1.4'/><circle cx='32' cy='24' r='11' fill='#efe0b8' stroke='#3a2a1a' stroke-width='1'/><path d='M26 28V22L29 24V20L32 23L35 20V24L38 22V28Z' fill='#e3c98f' stroke='#9c7a45' stroke-width='1'/>",
        ["ribbon_fine"] =
            "<path d='M24 34L16 60L24 55L29 61L32 38Z' fill='#2f6fa8' stroke='#3a2a1a' stroke-width='1' stroke-linejoin='round'/><path d='M40 34L48 60L40 55L35 61L32 38Z' fill='#2f6fa8' stroke='#3a2a1a' stroke-width='1' stroke-linejoin='round'/><circle cx='32' cy='24' r='17' fill='#3e8fd6' stroke='#3a2a1a' stroke-width='1.4'/><circle cx='32' cy='24' r='11' fill='#9cc8f0' stroke='#3a2a1a' stroke-width='1'/><path d='M26 28V22L29 24V20L32 23L35 20V24L38 22V28Z' fill='#e3c98f' stroke='#9c7a45' stroke-width='1'/>",
        ["ribbon_grand"] =
            "<path d='M24 34L16 60L24 55L29 61L32 38Z' fill='#a8382a' stroke='#3a2a1a' stroke-width='1' stroke-linejoin='round'/><path d='M40 34L48 60L40 55L35 61L32 38Z' fill='#a8382a' stroke='#3a2a1a' stroke-width='1' stroke-linejoin='round'/><circle cx='32' cy='24' r='17' fill='#e0503c' stroke='#3a2a1a' stroke-width='1.4'/><circle cx='32' cy='24' r='11' fill='#f5a596' stroke='#3a2a1a' stroke-width='1'/><path d='M26 28V22L29 24V20L32 23L35 20V24L38 22V28Z' fill='#e3c98f' stroke='#9c7a45' stroke-width='1'/>",
        ["ribbon_legendary"] =
            "<path d='M24 34L16 60L24 55L29 61L32 38Z' fill='#c99a1c' stroke='#3a2a1a' stroke-width='1' stroke-linejoin='round'/><path d='M40 34L48 60L40 55L35 61L32 38Z' fill='#c99a1c' stroke='#3a2a1a' stroke-width='1' stroke-linejoin='round'/><circle cx='32' cy='24' r='17' fill='#f2c230' stroke='#3a2a1a' stroke-width='1.4'/><circle cx='32' cy='24' r='11' fill='#fff0b0' stroke='#3a2a1a' stroke-width='1'/><path d='M26 28V22L29 24V20L32 23L35 20V24L38 22V28Z' fill='#e3c98f' stroke='#9c7a45' stroke-width='1'/>",
        ["kite"] =
            // a red and yellow diamond kite on its cross of sticks, with a tail of bows and the line running down to the corner
            "<path d='M34 4L52 22L34 46L16 22Z' fill='#f2c23a' stroke='#a07d1f' stroke-width='1.6' stroke-linejoin='round'/>" +
            "<path d='M34 4L52 22L34 22Z' fill='#e0503c'/><path d='M34 22L16 22L34 46Z' fill='#e0503c'/>" +
            "<path d='M34 4L52 22L34 46L16 22Z' fill='none' stroke='#9a2f1f' stroke-width='1.6' stroke-linejoin='round'/>" +
            "<path d='M34 4V46M16 22H52' stroke='#6b4a2f' stroke-width='1.4'/>" +
            "<path d='M34 46C30 50 38 53 33 57C29 60 34 62 31 64' fill='none' stroke='#6b6f75' stroke-width='1'/>" +
            "<path d='M31 50.5L27 48.5V52.5ZM31 50.5L35 48.5V52.5Z' fill='#2fa8a0'/><path d='M33 57L29 55V59ZM33 57L37 55V59Z' fill='#e0503c'/>" +
            "<path d='M34 26C20 34 10 46 4 62' fill='none' stroke='#e4e8ec' stroke-width='1.2'/>",
        ["disc"] =
            // an orange flying disc seen from a little above, with its white ring and little yellow sun, sailing over the sand
            // with a few lines of speed behind it, and a paw print below
            "<ellipse cx='36' cy='50' rx='17' ry='3.2' fill='#000' opacity='0.12'/>" +
            "<ellipse cx='36' cy='27' rx='24' ry='10.5' fill='#c24a1a'/>" +
            "<ellipse cx='36' cy='24' rx='24' ry='10.5' fill='#f2662a'/>" +
            "<ellipse cx='36' cy='23' rx='16' ry='6.8' fill='none' stroke='#faf4e6' stroke-width='2'/>" +
            "<ellipse cx='42' cy='22.5' rx='4' ry='1.8' fill='#ffd23f'/>" +
            "<ellipse cx='30' cy='19.5' rx='9' ry='2.2' fill='#fff' opacity='0.35'/>" +
            "<path d='M3 20H10M2 26H8M5 32H11' stroke='#9fb4c2' stroke-width='1.8' stroke-linecap='round'/>" +
            "<g fill='#a8875f'><ellipse cx='16' cy='55' rx='3.2' ry='2.6'/><circle cx='12' cy='50.5' r='1.3'/><circle cx='15' cy='49' r='1.3'/>" +
            "<circle cx='18.5' cy='49.2' r='1.3'/><circle cx='21' cy='51.2' r='1.3'/></g>",
        ["board_log"] =
            "<g transform='rotate(-38 32 32)'><path d='M32 3C41 12 43 30 42 46C41 56 37 61 32 61C27 61 23 56 22 46C21 30 23 12 32 3Z' fill='#f2c23a' stroke='#a07d1f' stroke-width='1.6'/>" +
            "<path d='M32 6V58' stroke='#f6f1e4' stroke-width='2.4'/><path d='M32 52L29 60H35Z' fill='#2a2f36'/></g>",
        ["board_fish"] =
            "<g transform='rotate(-38 32 32)'><path d='M32 3C41 12 43 30 42 46C41 56 37 61 32 61C27 61 23 56 22 46C21 30 23 12 32 3Z' fill='#2fa8a0' stroke='#1d6f69' stroke-width='1.6'/>" +
            "<path d='M32 6V58' stroke='#f6f1e4' stroke-width='2.4'/><path d='M32 52L29 60H35Z' fill='#2a2f36'/></g>",
        ["board_rocket"] =
            "<g transform='rotate(-38 32 32)'><path d='M32 3C41 12 43 30 42 46C41 56 37 61 32 61C27 61 23 56 22 46C21 30 23 12 32 3Z' fill='#e8604a' stroke='#9a2f1f' stroke-width='1.6'/>" +
            "<path d='M32 6V58' stroke='#f6f1e4' stroke-width='2.4'/><path d='M32 52L29 60H35Z' fill='#2a2f36'/></g>",
        ["rod"] =
            "<path d='M8 56L54 8' stroke='#5a3a24' stroke-width='2.6' stroke-linecap='round'/>" +
            "<path d='M8 56L20 43.5' stroke='#2b2f35' stroke-width='5' stroke-linecap='round'/>" +
            "<circle cx='23' cy='45' r='5.4' fill='#c9ced4' stroke='#5f6771' stroke-width='1.4'/><circle cx='23' cy='45' r='1.8' fill='#5f6771'/>" +
            "<path d='M23 45L27 49' stroke='#2b2f35' stroke-width='2' stroke-linecap='round'/>" +
            "<g fill='none' stroke='#9aa3ad' stroke-width='1.2'><circle cx='32' cy='31.5' r='1.4'/><circle cx='42' cy='21' r='1.2'/></g>" +
            "<path d='M54 8C57 18 56 30 52 40' fill='none' stroke='#e4e8ec' stroke-width='1'/>" +
            "<path d='M52 40V42' stroke='#e4e8ec' stroke-width='1'/>" +
            "<circle cx='52' cy='46' r='4' fill='#f4f1e8' stroke='#6b6f75' stroke-width='1'/><path d='M48 46A4 4 0 0 1 56 46Z' fill='#e0503c'/>" +
            "<path d='M43 53C46 51.5 49 54.5 52 53C55 51.5 58 54.5 61 53' fill='none' stroke='#5b9fd0' stroke-width='1.8' stroke-linecap='round'/>",
        ["dive"] =
            // the mask and snorkel, with a fin behind
            "<path d='M36 30L52 10C55 7 60 9 59 13L50 40C49 43 46 44 43 42Z' fill='#2f8fd0' stroke='#1d5f8f' stroke-width='1.6' stroke-linejoin='round'/>" +
            "<path d='M42 30L54 13M46 33L56 17' stroke='#6cb8e8' stroke-width='1.6' stroke-linecap='round'/>" +
            "<path d='M8 22C14 20 30 20 38 23' fill='none' stroke='#2b2f35' stroke-width='3' stroke-linecap='round'/>" +
            "<path d='M8 30C8 26 10 24 14 24H34C38 24 40 26 40 30V36C40 40 38 42 34 42H27L24 38L21 42H14C10 42 8 40 8 36Z' fill='#2b2f35' stroke='#15181a' stroke-width='1.4' stroke-linejoin='round'/>" +
            "<path d='M12 31C12 29 13 28 15 28H22V38H15C13 38 12 37 12 35Z' fill='#8fcbe8'/><path d='M26 28H33C35 28 36 29 36 31V35C36 37 35 38 33 38H26Z' fill='#8fcbe8'/>" +
            "<path d='M14 30L18 30' stroke='#e9f7ff' stroke-width='1.4' stroke-linecap='round'/>" +
            "<path d='M6 52V20C6 17 8 15 10 15' fill='none' stroke='#f2c230' stroke-width='3.4' stroke-linecap='round'/>" +
            "<path d='M6 52C6 55 9 56 12 55' fill='none' stroke='#f2c230' stroke-width='3.4' stroke-linecap='round'/><rect x='3' y='12' width='7' height='4' rx='1.5' fill='#e0503c'/>",
        ["net"] =
            "<path d='M8 58L30 34' stroke='#a86b3c' stroke-width='3.4' stroke-linecap='round'/><path d='M8 58L15 50.4' stroke='#2b2f35' stroke-width='4.6' stroke-linecap='round'/>" +
            "<path d='M30 34C30 46 40 56 48 54C54 52 56 44 52 36' fill='#e9e3d2' opacity='0.45'/>" +
            "<g fill='none' stroke='#b9b2a2' stroke-width='1'><path d='M33 34C34 44 41 52 47 52'/><path d='M38 30C40 40 45 48 50 49'/><path d='M44 28C46 36 50 42 53 43'/>" +
            "<path d='M31 39C38 38 45 35 52 30'/><path d='M34 46C41 44 48 41 54 37'/><path d='M40 52C46 49 51 46 54 43'/></g>" +
            "<ellipse cx='42' cy='28' rx='13' ry='8' transform='rotate(-32 42 28)' fill='none' stroke='#6b6f75' stroke-width='2.6'/>",
        ["bait_shrimp"] =
            // a little tin of shrimp with its lid off, two curled pink shrimp on top
            "<ellipse cx='32' cy='50' rx='20' ry='6' fill='#000' opacity='0.12'/>" +
            "<path d='M12 30V46C12 50 20 53 32 53C44 53 52 50 52 46V30Z' fill='#c9ced4' stroke='#6b737c' stroke-width='1.6'/>" +
            "<ellipse cx='32' cy='30' rx='20' ry='6' fill='#8a929b' stroke='#6b737c' stroke-width='1.6'/>" +
            "<path d='M13 38H51' stroke='#2f8fd0' stroke-width='5'/>" +
            "<g fill='#f29a8a' stroke='#c0604e' stroke-width='1.2'><path d='M20 30C20 22 30 20 33 26C30 25 26 26 26 31Z'/><path d='M34 30C35 21 46 21 47 28C44 25 40 26 39 31Z'/></g>" +
            "<g stroke='#c0604e' stroke-width='1' fill='none'><path d='M21 25L17 21M23 23L20 18'/><path d='M36 24L33 19M38 23L37 17'/></g>",
        ["bait_glow"] =
            // a small fish-shaped lure that glows green, with its hook, on a dark night
            "<rect x='4' y='4' width='56' height='56' rx='8' fill='#1c2a3e'/>" +
            "<circle cx='30' cy='30' r='16' fill='#7dffb0' opacity='0.22'/><circle cx='30' cy='30' r='10' fill='#7dffb0' opacity='0.3'/>" +
            "<path d='M16 30C20 22 34 22 40 30C34 38 20 38 16 30Z' fill='#b8ffd4' stroke='#4fd48a' stroke-width='1.4'/>" +
            "<path d='M40 30L47 25V35Z' fill='#7dffb0'/><circle cx='21' cy='29' r='1.6' fill='#1c2a3e'/>" +
            "<path d='M12 30H16' stroke='#c9ced4' stroke-width='1.4'/>" +
            "<path d='M32 37V45C32 49 37 49 37 45' fill='none' stroke='#c9ced4' stroke-width='1.6' stroke-linecap='round'/>" +
            "<g fill='#fff6c0'><circle cx='50' cy='12' r='1'/><circle cx='12' cy='50' r='0.8'/><circle cx='54' cy='46' r='0.8'/></g>",
        ["reel"] =
            // a bigger reel with a silver spool, a gold rim and a crank
            "<ellipse cx='32' cy='54' rx='18' ry='4' fill='#000' opacity='0.12'/>" +
            "<rect x='29' y='6' width='6' height='14' rx='1.5' fill='#5f6771'/>" +
            "<circle cx='32' cy='34' r='17' fill='#c9ced4' stroke='#5f6771' stroke-width='2'/>" +
            "<circle cx='32' cy='34' r='12' fill='none' stroke='#d9a83a' stroke-width='2.4'/>" +
            "<circle cx='32' cy='34' r='5' fill='#5f6771'/>" +
            "<path d='M32 34L46 44' stroke='#2b2f35' stroke-width='3' stroke-linecap='round'/><circle cx='47' cy='45' r='3.4' fill='#e0503c'/>" +
            "<path d='M20 26A14 14 0 0 1 30 20.5' fill='none' stroke='#f4f6f8' stroke-width='1.6' stroke-linecap='round'/>",
        ["long_rod"] =
            // a long rod laid corner to corner, reaching well past the old one's length
            "<path d='M4 60L62 2' stroke='#2a3038' stroke-width='2.2' stroke-linecap='round'/>" +
            "<path d='M4 60L14 50' stroke='#c9a36a' stroke-width='5' stroke-linecap='round'/>" +
            "<circle cx='17' cy='51' r='4.4' fill='#c9ced4' stroke='#5f6771' stroke-width='1.2'/>" +
            "<g fill='none' stroke='#9aa3ad' stroke-width='1.1'><circle cx='27' cy='38' r='1.3'/><circle cx='38' cy='27' r='1.2'/><circle cx='49' cy='16' r='1'/></g>" +
            "<path d='M62 2C63 16 60 30 54 40' fill='none' stroke='#e4e8ec' stroke-width='0.9'/>" +
            "<path d='M40 52C44 50 48 54 52 52C56 50 60 54 63 52' fill='none' stroke='#5b9fd0' stroke-width='1.8' stroke-linecap='round'/>" +
            "<circle cx='54' cy='44' r='3' fill='#f4f1e8' stroke='#6b6f75' stroke-width='0.8'/><path d='M51 44A3 3 0 0 1 57 44Z' fill='#e0503c'/>",
        ["volleyball"] =
            // the court's beach ball, in white, sunny yellow and sea blue panels, on its shadow in the sand
            "<ellipse cx='32' cy='55' rx='17' ry='3.6' fill='#000' opacity='0.18'/>" +
            "<circle cx='32' cy='32' r='20' fill='#f6f2e6'/>" +
            "<path d='M32 12C24 20 22 32 26 44C29 50 33 52 32 52C42 50 50 42 51 33C44 34 37 28 32 12Z' fill='#f2c23a'/>" +
            "<path d='M13 28C20 30 28 28 35 22C40 18 41 14 41 14C47 17 51 23 52 30C42 36 26 38 13 28Z' fill='#2f72b8'/>" +
            "<circle cx='32' cy='32' r='20' fill='none' stroke='#3a3f44' stroke-width='1.6'/>" +
            "<ellipse cx='25' cy='22' rx='4.5' ry='2.6' transform='rotate(-35 25 22)' fill='#fff' opacity='0.55'/>",
        ["aquarium"] =
            // the bare glass tank with its lit hood on the wooden cabinet, a fish in the water and its doors below
            "<rect x='10' y='8' width='44' height='5' rx='1.2' fill='#23292e'/><rect x='16' y='12' width='32' height='1.6' fill='#fff1cc'/>" +
            "<rect x='11' y='13' width='42' height='24' fill='#bfe6ef' stroke='#8fcfc4' stroke-width='1.6'/>" +
            "<rect x='12' y='17' width='40' height='19' fill='#4fb6d4' opacity='0.55'/><path d='M12 17H52' stroke='#e2f6f8' stroke-width='1.2'/>" +
            "<path d='M28 26C31 22.5 37 22.5 40 26C37 29.5 31 29.5 28 26Z' fill='#f28a1e'/><path d='M40 26L45 22.5V29.5Z' fill='#f28a1e'/><circle cx='31' cy='25.4' r='0.9' fill='#23292e'/>" +
            "<g fill='#eafcff'><circle cx='22' cy='22' r='1.3'/><circle cx='20' cy='27' r='0.9'/></g>" +
            "<rect x='8' y='37' width='48' height='4' rx='1' fill='#4a3020'/>" +
            "<rect x='10' y='41' width='44' height='17' fill='#7a5433' stroke='#4a3020' stroke-width='1.4'/>" +
            "<path d='M32 41V58' stroke='#4a3020' stroke-width='1.4'/><g fill='#c9a25a'><circle cx='29' cy='49.5' r='1.3'/><circle cx='35' cy='49.5' r='1.3'/></g>",
        ["bone"] = bone("#f1e9d6", "#b5a684"),
        ["gull_scraps"] =
            // a brown paper bag with its top rolled down, a few pink scraps spilling out on the sand, and a gull's feather
            "<ellipse cx='32' cy='54' rx='24' ry='4' fill='#d9c08a' opacity='0.7'/>" +
            "<path d='M16 22L44 22L46 54L14 54Z' fill='#c89a62' stroke='#7d5a32' stroke-width='1.6' stroke-linejoin='round'/>" +
            "<path d='M15.4 22L44.6 22L45 29L15 29Z' fill='#b0844f' stroke='#7d5a32' stroke-width='1.4' stroke-linejoin='round'/>" +
            "<path d='M22 36Q30 40 38 36' stroke='#7d5a32' stroke-width='1.2' fill='none'/>" +
            "<g fill='#e8a08c' stroke='#b0634e' stroke-width='1'><path d='M46 50L52 48L53 52L47 53Z'/><path d='M53 54L58 53L58 56L53 57Z'/><path d='M44 56L48 55L49 58L45 58Z'/></g>" +
            "<path d='M50 18Q58 22 56 36Q50 28 50 18Z' fill='#f6f4ee' stroke='#9aa0a6' stroke-width='1.2'/>" +
            "<path d='M50 18Q53 27 56 36' stroke='#9aa0a6' stroke-width='1' fill='none'/>",

        // ---------------------------------------------------------------- camp decor
        ["decor_rug"] =
            "<path d='M8 22L56 22L60 44L4 44Z' fill='#c9563c' stroke='#8a3522' stroke-width='1.6' stroke-linejoin='round'/>" +
            "<path d='M7 27H57M6 32.5H58M5.2 38.5H58.8' stroke='#f2c230' stroke-width='2.6'/>" +
            "<path d='M6.6 30H57.4M5.6 35.5H58.4' stroke='#3e6f8f' stroke-width='1.6'/>" +
            "<g stroke='#e9dcc0' stroke-width='1.2' stroke-linecap='round'><path d='M10 44V49M16 44V49M22 44V49M28 44V49M34 44V49M40 44V49M46 44V49M52 44V49M58 44V49'/>" +
            "<path d='M12 22V17M18 22V17M24 22V17M30 22V17M36 22V17M42 22V17M48 22V17M54 22V17'/></g>",
        ["decor_sign"] =
            "<path d='M32 30V60' stroke='#7a4a26' stroke-width='4.4' stroke-linecap='round'/>" +
            "<path d='M6 14H54L60 24L54 34H6Z' fill='#c48a52' stroke='#6b3f1f' stroke-width='1.8' stroke-linejoin='round'/>" +
            "<path d='M8 20H52M8 28H52' stroke='#a8703c' stroke-width='1' opacity='0.8'/>" +
            "<path d='M12 22H40M12 26.5H32' stroke='#f4f1e8' stroke-width='2.4' stroke-linecap='round'/>" +
            "<circle cx='9.5' cy='17.5' r='1.1' fill='#4a2e1c'/><circle cx='9.5' cy='30.5' r='1.1' fill='#4a2e1c'/>",
        ["decor_lights"] =
            "<g stroke='#7a4a26' stroke-width='3' stroke-linecap='round'><path d='M6 14V60'/><path d='M58 14V60'/></g>" +
            "<path d='M6 16C20 34 44 34 58 16' fill='none' stroke='#3a3f45' stroke-width='1.2'/>" +
            "<g fill='#ffd86b' stroke='#b88a1f' stroke-width='0.8'><circle cx='13' cy='25' r='3'/><circle cx='22' cy='29.4' r='3'/><circle cx='32' cy='30.6' r='3'/><circle cx='42' cy='29.4' r='3'/><circle cx='51' cy='25' r='3'/></g>" +
            "<g fill='#ffe9a8' opacity='0.45'><circle cx='13' cy='25' r='6'/><circle cx='22' cy='29.4' r='6'/><circle cx='32' cy='30.6' r='6'/><circle cx='42' cy='29.4' r='6'/><circle cx='51' cy='25' r='6'/></g>",
        ["decor_cooler"] =
            "<path d='M8 28H56V52C56 54 54.5 55.5 52.5 55.5H11.5C9.5 55.5 8 54 8 52Z' fill='#e0503c' stroke='#9a2f1f' stroke-width='1.6'/>" +
            "<path d='M8 28V24C8 22 9.5 20.5 11.5 20.5H52.5C54.5 20.5 56 22 56 24V28Z' fill='#f4f1e8' stroke='#9a2f1f' stroke-width='1.6'/>" +
            "<path d='M24 20.5V16C24 14.5 25 13.5 26.5 13.5H37.5C39 13.5 40 14.5 40 16V20.5' fill='none' stroke='#f4f1e8' stroke-width='3'/>" +
            "<rect x='8' y='40' width='48' height='4' fill='#f4f1e8'/><rect x='12' y='31' width='14' height='5' rx='1.5' fill='#f08a76'/>",
        ["decor_palms"] =
            "<path d='M31 52C32 42 30 32 33 22' fill='none' stroke='#8a6440' stroke-width='3.6' stroke-linecap='round'/>" +
            "<g fill='#3f9a4a' stroke='#26682f' stroke-width='1.2' stroke-linejoin='round'>" +
            "<path d='M33 22C26 14 16 14 8 20C17 18 25 20 33 22Z'/><path d='M33 22C40 13 50 13 58 19C49 17 41 19 33 22Z'/>" +
            "<path d='M33 22C28 22 20 28 18 36C23 30 28 26 33 22Z'/><path d='M33 22C38 22 46 28 48 36C43 30 38 26 33 22Z'/><path d='M33 22C31 15 34 8 40 5C37 11 35 16 33 22Z'/></g>" +
            "<path d='M18 48H46L42 61H22Z' fill='#c46a3c' stroke='#8a4422' stroke-width='1.6' stroke-linejoin='round'/><rect x='16' y='45' width='32' height='5' rx='1.5' fill='#d47d4c' stroke='#8a4422' stroke-width='1.4'/>",
        ["decor_umbrella"] =
            "<path d='M28 16V58' stroke='#ececec' stroke-width='2.4' stroke-linecap='round'/>" +
            "<path d='M4 24C8 10 48 10 52 24Z' fill='#f4f1e8' stroke='#9a2f1f' stroke-width='1.4' stroke-linejoin='round'/>" +
            "<path d='M4 24C8 10 16 11 18 11.5C14 14 12 18 13.5 24Z' fill='#e0503c'/><path d='M28 10C24 13 22 18 23 24H33C34 18 32 13 28 10Z' fill='#e0503c'/>" +
            "<path d='M38 11.5C40 11 48 10 52 24H42.5C44 18 42 14 38 11.5Z' fill='#e0503c'/>" +
            "<path d='M32 50L60 44M34 50L38 58M56 45L58 56' stroke='#7a4a26' stroke-width='2' stroke-linecap='round'/>" +
            "<path d='M32 49L48 45.8L60 36' fill='none' stroke='#3e8fd6' stroke-width='3.6' stroke-linecap='round' stroke-linejoin='round'/>",
        ["decor_surf"] =
            "<path d='M6 52H58M10 52V58M54 52V58' stroke='#9a7650' stroke-width='3' stroke-linecap='round'/>" +
            "<path d='M8 36H56' stroke='#9a7650' stroke-width='2.4' stroke-linecap='round'/>" +
            "<path d='M16 52C12 40 12 20 18 6C24 20 24 40 20 52Z' fill='#f2c230' stroke='#a07d1f' stroke-width='1.4'/><path d='M18 10V50' stroke='#e0503c' stroke-width='1.6'/>" +
            "<path d='M30 52C26 42 26 24 32 10C38 24 38 42 34 52Z' fill='#3e8fd6' stroke='#225c91' stroke-width='1.4'/><path d='M27.5 34H36.5' stroke='#f4f1e8' stroke-width='3'/>" +
            "<path d='M44 52C40 40 40 22 46 8C52 22 52 40 48 52Z' fill='#4fb38a' stroke='#2b7a5a' stroke-width='1.4'/><circle cx='46' cy='28' r='3' fill='#f4f1e8'/>",
        ["decor_tiki"] =
            "<g stroke='#a8865a' stroke-width='3.4' stroke-linecap='round'><path d='M18 28V60'/><path d='M46 28V60'/></g>" +
            "<g stroke='#7a5a36' stroke-width='1.2'><path d='M16 36H20M16 44H20M16 52H20M44 36H48M44 44H48M44 52H48'/></g>" +
            "<g fill='#8a6440' stroke='#5a3e24' stroke-width='1.2'><path d='M13 20H23L21 29H15Z'/><path d='M41 20H51L49 29H43Z'/></g>" +
            "<path d='M18 20C12 15 15 9 18 4C19 9 24 11 22 17C21 19 20 20 18 20Z' fill='#f08a2c'/><path d='M18 19C16 17 17 13 18.5 11C19 14 21 15 20 18Z' fill='#ffd86b'/>" +
            "<path d='M46 20C40 15 43 9 46 4C47 9 52 11 50 17C49 19 48 20 46 20Z' fill='#f08a2c'/><path d='M46 19C44 17 45 13 46.5 11C47 14 49 15 48 18Z' fill='#ffd86b'/>",

        ["decor_darts"] =
            "<path d='M32 52V62' stroke='#7a5538' stroke-width='3.4' stroke-linecap='round'/>" +
            "<rect x='8' y='6' width='48' height='48' rx='3' fill='#6a4628' stroke='#4a2f1a' stroke-width='1.4'/>" +
            "<circle cx='32' cy='30' r='21.5' fill='#1a1a1a'/><circle cx='32' cy='30' r='17' fill='#ece0bf'/>" +
            "<path d='M32 30L29.5 14.2L34.5 14.2ZM32 30L39.3 15.7L43.3 18.7ZM32 30L46.3 22.7L47.8 27.5ZM32 30L47.8 32.5L46.3 37.3ZM32 30L43.3 41.3L39.3 44.3ZM32 30L34.5 45.8L29.5 45.8ZM32 30L24.7 44.3L20.7 41.3ZM32 30L17.7 37.3L16.2 32.5ZM32 30L16.2 27.5L17.7 22.7ZM32 30L20.7 18.7L24.7 15.7Z' fill='#1c1c1c'/>" +
            "<path d='M29.6 15.0L29.3 13.2L34.7 13.2L34.4 15.0ZM30.6 20.9L30.3 19.3L33.7 19.3L33.4 20.9ZM38.9 16.5L39.7 14.9L44.0 18.0L42.7 19.3ZM36.2 21.8L36.9 20.4L39.6 22.4L38.5 23.5ZM45.5 23.1L47.1 22.3L48.8 27.3L47.0 27.6ZM40.2 25.8L41.6 25.1L42.7 28.3L41.1 28.6ZM47.0 32.4L48.8 32.7L47.1 37.7L45.5 36.9ZM41.1 31.4L42.7 31.7L41.6 34.9L40.2 34.2ZM42.7 40.7L44.0 42.0L39.7 45.1L38.9 43.5ZM38.5 36.5L39.6 37.6L36.9 39.6L36.2 38.2ZM34.4 45.0L34.7 46.8L29.3 46.8L29.6 45.0ZM33.4 39.1L33.7 40.7L30.3 40.7L30.6 39.1ZM25.1 43.5L24.3 45.1L20.0 42.0L21.3 40.7ZM27.8 38.2L27.1 39.6L24.4 37.6L25.5 36.5ZM18.5 36.9L16.9 37.7L15.2 32.7L17.0 32.4ZM23.8 34.2L22.4 34.9L21.3 31.7L22.9 31.4ZM17.0 27.6L15.2 27.3L16.9 22.3L18.5 23.1ZM22.9 28.6L21.3 28.3L22.4 25.1L23.8 25.8ZM21.3 19.3L20.0 18.0L24.3 14.9L25.1 16.5ZM25.5 23.5L24.4 22.4L27.1 20.4L27.8 21.8Z' fill='#cf3a2c'/>" +
            "<path d='M34.4 15.0L34.7 13.2L39.7 14.9L38.9 16.5ZM33.4 20.9L33.7 19.3L36.9 20.4L36.2 21.8ZM42.7 19.3L44.0 18.0L47.1 22.3L45.5 23.1ZM38.5 23.5L39.6 22.4L41.6 25.1L40.2 25.8ZM47.0 27.6L48.8 27.3L48.8 32.7L47.0 32.4ZM41.1 28.6L42.7 28.3L42.7 31.7L41.1 31.4ZM45.5 36.9L47.1 37.7L44.0 42.0L42.7 40.7ZM40.2 34.2L41.6 34.9L39.6 37.6L38.5 36.5ZM38.9 43.5L39.7 45.1L34.7 46.8L34.4 45.0ZM36.2 38.2L36.9 39.6L33.7 40.7L33.4 39.1ZM29.6 45.0L29.3 46.8L24.3 45.1L25.1 43.5ZM30.6 39.1L30.3 40.7L27.1 39.6L27.8 38.2ZM21.3 40.7L20.0 42.0L16.9 37.7L18.5 36.9ZM25.5 36.5L24.4 37.6L22.4 34.9L23.8 34.2ZM17.0 32.4L15.2 32.7L15.2 27.3L17.0 27.6ZM22.9 31.4L21.3 31.7L21.3 28.3L22.9 28.6ZM18.5 23.1L16.9 22.3L20.0 18.0L21.3 19.3ZM23.8 25.8L22.4 25.1L24.4 22.4L25.5 23.5ZM25.1 16.5L24.3 14.9L29.3 13.2L29.6 15.0ZM27.8 21.8L27.1 20.4L30.3 19.3L30.6 20.9Z' fill='#2e8a4b'/>" +
            "<circle cx='32' cy='30' r='2.6' fill='#2e8a4b'/><circle cx='32' cy='30' r='1.2' fill='#cf3a2c'/>" +
            "<path d='M35 27L46 17' stroke='#b9c0c6' stroke-width='1.8' stroke-linecap='round'/>" +
            "<path d='M45 18L49 11M46 19L53 16M44 17L50 14' stroke='#e8604a' stroke-width='2.2' stroke-linecap='round'/>",

        ["darts_line_0"] =
            "<rect x='2' y='48' width='60' height='12' rx='3' fill='#ead8b0'/>" +
            "<path d='M48 8V50' stroke='#7a5538' stroke-width='3' stroke-linecap='round'/>" +
            "<rect x='38' y='4' width='20' height='20' rx='2' fill='#5a3d26'/>" +
            "<circle cx='48' cy='14' r='8.5' fill='#1a1a1a'/><circle cx='48' cy='14' r='6.2' fill='#ece0bf'/><circle cx='48' cy='14' r='4' fill='#cf3a2c'/><circle cx='48' cy='14' r='2.2' fill='#ece0bf'/><circle cx='48' cy='14' r='1.1' fill='#2e8a4b'/>" +
            "<path d='M27 52H37' stroke='#7a5538' stroke-width='3.4' stroke-linecap='round'/>" +
            "<circle cx='33.1' cy='36.8' r='1.3' fill='#e8604a'/><circle cx='34.2' cy='29.1' r='1.3' fill='#e8604a'/><circle cx='35.4' cy='23.0' r='1.3' fill='#e8604a'/><circle cx='36.5' cy='18.5' r='1.3' fill='#e8604a'/><circle cx='37.6' cy='15.5' r='1.3' fill='#e8604a'/><circle cx='38.8' cy='14.1' r='1.3' fill='#e8604a'/><circle cx='39.9' cy='14.3' r='1.3' fill='#e8604a'/>",
        ["darts_line_1"] =
            "<rect x='2' y='48' width='60' height='12' rx='3' fill='#ead8b0'/>" +
            "<path d='M48 8V50' stroke='#7a5538' stroke-width='3' stroke-linecap='round'/>" +
            "<rect x='38' y='4' width='20' height='20' rx='2' fill='#5a3d26'/>" +
            "<circle cx='48' cy='14' r='8.5' fill='#1a1a1a'/><circle cx='48' cy='14' r='6.2' fill='#ece0bf'/><circle cx='48' cy='14' r='4' fill='#cf3a2c'/><circle cx='48' cy='14' r='2.2' fill='#ece0bf'/><circle cx='48' cy='14' r='1.1' fill='#2e8a4b'/>" +
            "<path d='M17 52H27' stroke='#7a5538' stroke-width='3.4' stroke-linecap='round'/>" +
            "<circle cx='24.4' cy='36.8' r='1.3' fill='#e8604a'/><circle cx='26.8' cy='29.1' r='1.3' fill='#e8604a'/><circle cx='29.1' cy='23.0' r='1.3' fill='#e8604a'/><circle cx='31.5' cy='18.5' r='1.3' fill='#e8604a'/><circle cx='33.9' cy='15.5' r='1.3' fill='#e8604a'/><circle cx='36.2' cy='14.1' r='1.3' fill='#e8604a'/><circle cx='38.6' cy='14.3' r='1.3' fill='#e8604a'/>",
        ["darts_line_2"] =
            "<rect x='2' y='48' width='60' height='12' rx='3' fill='#ead8b0'/>" +
            "<path d='M48 8V50' stroke='#7a5538' stroke-width='3' stroke-linecap='round'/>" +
            "<rect x='38' y='4' width='20' height='20' rx='2' fill='#5a3d26'/>" +
            "<circle cx='48' cy='14' r='8.5' fill='#1a1a1a'/><circle cx='48' cy='14' r='6.2' fill='#ece0bf'/><circle cx='48' cy='14' r='4' fill='#cf3a2c'/><circle cx='48' cy='14' r='2.2' fill='#ece0bf'/><circle cx='48' cy='14' r='1.1' fill='#2e8a4b'/>" +
            "<path d='M3 52H13' stroke='#7a5538' stroke-width='3.4' stroke-linecap='round'/>" +
            "<circle cx='12.1' cy='36.8' r='1.3' fill='#e8604a'/><circle cx='16.2' cy='29.1' r='1.3' fill='#e8604a'/><circle cx='20.4' cy='23.0' r='1.3' fill='#e8604a'/><circle cx='24.5' cy='18.5' r='1.3' fill='#e8604a'/><circle cx='28.6' cy='15.5' r='1.3' fill='#e8604a'/><circle cx='32.8' cy='14.1' r='1.3' fill='#e8604a'/><circle cx='36.9' cy='14.3' r='1.3' fill='#e8604a'/>",

        // ---------------------------------------------------------------- the aquarium tank (unity/AQUARIUM_DECOR_PLAN.md 3 C)
        ["tank_sand"] =
            "<rect x='6' y='42' width='52' height='12' rx='2' fill='#e9d3a6' stroke='#c9b183' stroke-width='1.4'/>" +
            "<path d='M10 42C18 30 46 30 54 42Z' fill='#dcc290' stroke='#c9b183' stroke-width='1.4' stroke-linejoin='round'/>" +
            "<g stroke='#8d8479' stroke-width='0.9'><circle cx='16' cy='48' r='2' fill='#b8aa96'/><circle cx='30' cy='50' r='1.6' fill='#8d8479'/>" +
            "<circle cx='44' cy='47.5' r='2.2' fill='#d8cbb4'/><circle cx='52' cy='50.5' r='1.4' fill='#b8aa96'/><circle cx='23' cy='46.5' r='1.3' fill='#8d8479'/></g>",
        ["tank_backdrop"] =
            "<rect x='10' y='8' width='44' height='48' rx='2' fill='#0e4f6e' stroke='#23292e' stroke-width='2'/>" +
            "<rect x='13' y='27' width='38' height='13' fill='#2a7ea0'/>" +
            "<rect x='13' y='13' width='38' height='14' fill='#58b9d6'/>" +
            "<path d='M13 40H51' stroke='#0e4f6e' stroke-width='1.2' opacity='0.6'/>",
        ["tank_pump"] =
            "<rect x='16' y='36' width='22' height='16' rx='2' fill='#23292e' stroke='#111417' stroke-width='1.4'/>" +
            "<rect x='19' y='39' width='16' height='3.4' rx='1' fill='#3a4048'/>" +
            "<rect x='24' y='29' width='6' height='8' rx='1' fill='#c9a25a' stroke='#8a6a2a' stroke-width='0.9'/>" +
            "<path d='M27 29C27 21 38 22 39 14' fill='none' stroke='#23292e' stroke-width='2.4' stroke-linecap='round'/>" +
            "<g fill='#eafcff' stroke='#9adfee' stroke-width='1'><circle cx='45' cy='11' r='3'/><circle cx='52' cy='19' r='2.2'/><circle cx='46' cy='25' r='1.6'/><circle cx='53' cy='32' r='1.2'/></g>",
        ["tank_tallgrass"] =
            "<rect x='6' y='54' width='52' height='6' rx='2' fill='#e9d3a6'/>" +
            "<g fill='none' stroke-linecap='round'>" +
            "<path d='M14 56C12 42 14 26 20 12' stroke='#6cc46a' stroke-width='3.4'/>" +
            "<path d='M24 56C24 40 22 28 28 16' stroke='#4fb59a' stroke-width='3'/>" +
            "<path d='M34 56C36 42 34 26 30 10' stroke='#6cc46a' stroke-width='3.4'/>" +
            "<path d='M44 56C46 44 44 30 50 18' stroke='#4fb59a' stroke-width='3'/>" +
            "<path d='M52 56C52 46 54 36 50 26' stroke='#a4d65e' stroke-width='2.6'/></g>",
        ["tank_carpet"] =
            "<rect x='6' y='50' width='52' height='8' rx='2' fill='#e9d3a6'/>" +
            "<g fill='none' stroke='#a4d65e' stroke-width='2.6' stroke-linecap='round'>" +
            "<path d='M12 52C11 46 13 42 15 40'/><path d='M17 52C17 45 15 42 16 39'/><path d='M22 52C23 46 21 43 22 40'/>" +
            "<path d='M40 52C39 46 41 42 43 40'/><path d='M45 52C45 45 43 42 44 39'/></g>" +
            "<circle cx='30' cy='49' r='4' fill='#3f8f43'/><circle cx='36' cy='51' r='2.6' fill='#3f8f43'/><circle cx='52' cy='50' r='3.4' fill='#3f8f43'/>",
        ["tank_rocks"] =
            "<rect x='6' y='52' width='52' height='6' rx='2' fill='#e9d3a6'/>" +
            "<g stroke='#454c50' stroke-width='1.6' stroke-linejoin='round'>" +
            "<path d='M14 52L8 42L16 32L28 34L30 46L24 52Z' fill='#737b80'/>" +
            "<path d='M30 52L28 38L38 30L50 34L54 46L46 52Z' fill='#565e63'/>" +
            "<path d='M38 30L44 22L54 26L50 34Z' fill='#737b80'/></g>",
        ["tank_driftwood"] =
            "<path d='M8 52L50 20' stroke='#8a6a4c' stroke-width='7' stroke-linecap='round'/>" +
            "<path d='M30 36L40 22' stroke='#8a6a4c' stroke-width='4' stroke-linecap='round'/>" +
            "<path d='M14 48L10 38' stroke='#8a6a4c' stroke-width='3.6' stroke-linecap='round'/>" +
            "<path d='M13 49L46 24' stroke='#6e5238' stroke-width='1.4' opacity='0.6'/>",
        ["tank_coral"] =
            "<g fill='none' stroke='#f07c8c' stroke-width='3.4' stroke-linecap='round'>" +
            "<path d='M20 54V38'/><path d='M20 42L13 33'/><path d='M20 40L28 31'/><path d='M13 33V25'/><path d='M28 31V23'/></g>" +
            "<circle cx='13' cy='23' r='2.4' fill='#f07c8c'/><circle cx='28' cy='21' r='2.4' fill='#f07c8c'/>" +
            "<path d='M38 52L36 42L45 35L56 39L56 50L47 54Z' fill='#f2a45a' stroke='#c77f3a' stroke-width='1.6' stroke-linejoin='round'/>" +
            "<path d='M41 44L50 41M41 48L52 45' stroke='#c77f3a' stroke-width='1.2'/>",
        ["tank_shells"] =
            "<path d='M10 52C12 40 22 29 38 24L45 31C34 37 26 45 22 53Z' fill='#f4e6d4' stroke='#c9b8a0' stroke-width='1.6' stroke-linejoin='round'/>" +
            "<path d='M17 47C23 39 30 33 38 29' fill='none' stroke='#c9b8a0' stroke-width='1.2'/>" +
            "<path d='M38 54A11 9 0 0 1 60 54Z' fill='#f0c0b0' stroke='#c99182' stroke-width='1.6' stroke-linejoin='round'/>" +
            "<path d='M44 54L47 46M49 54L49 45M54 54L51 46' stroke='#c99182' stroke-width='1.1'/>",
        ["tank_helmet"] =
            "<rect x='28.5' y='10' width='7' height='7' rx='1.2' fill='#c9a25a' stroke='#8a6a2a' stroke-width='1.1'/>" +
            "<circle cx='32' cy='34' r='17' fill='#c9a25a' stroke='#8a6a2a' stroke-width='1.8'/>" +
            "<circle cx='32' cy='34' r='7.5' fill='#23292e' stroke='#c9a25a' stroke-width='2'/>" +
            "<g fill='#8a6a2a'><circle cx='32' cy='23.5' r='1.5'/><circle cx='41.5' cy='28.7' r='1.5'/><circle cx='41.5' cy='39.3' r='1.5'/>" +
            "<circle cx='32' cy='44.5' r='1.5'/><circle cx='22.5' cy='39.3' r='1.5'/><circle cx='22.5' cy='28.7' r='1.5'/></g>" +
            "<path d='M8 50C18 46 46 46 56 50L56 58H8Z' fill='#e9d3a6'/>",
        ["tank_chest"] =
            "<rect x='12' y='34' width='40' height='18' rx='1.5' fill='#7a5433' stroke='#4a3020' stroke-width='1.6'/>" +
            "<path d='M12 34Q32 22 52 34Z' fill='#8a6a4c' stroke='#4a3020' stroke-width='1.6' stroke-linejoin='round'/>" +
            "<g fill='#c9a25a' stroke='#8a6a2a' stroke-width='0.8'><rect x='18' y='28.5' width='5' height='23.5'/><rect x='41' y='28.5' width='5' height='23.5'/></g>" +
            "<rect x='29' y='36' width='6' height='7' rx='1' fill='#c9a25a' stroke='#8a6a2a' stroke-width='0.9'/>",
        ["tank_wreck"] =
            "<path d='M6 52H58' stroke='#e9d3a6' stroke-width='7' stroke-linecap='round'/>" +
            "<path d='M8 40L52 32L56 36C54 46 44 52 30 52C18 52 10 48 8 44Z' fill='#8a6a4c' stroke='#5f4630' stroke-width='1.6' stroke-linejoin='round'/>" +
            "<path d='M13 40L49 34' stroke='#6e5238' stroke-width='1.4'/>" +
            "<path d='M30 36L26 14' stroke='#8a6a4c' stroke-width='3.4' stroke-linecap='round'/>" +
            "<path d='M26 14L31 17' stroke='#5f4630' stroke-width='2' stroke-linecap='round'/>" +
            "<rect x='38' y='27' width='9' height='6' rx='1' fill='#5f4630'/>",

        // ---------------------------------------------------------------- the Marigold's gold
        ["gold_cart"] = cart("#e8b93a", "#efe3c4", "#d8a830") +
            "<path d='M50 34L51 36.4L53.4 37.4L51 38.4L50 40.8L49 38.4L46.6 37.4L49 36.4Z' fill='#fff6c8'/>",
        ["marigold_boat"] = boat("#f4f1e8", "#e0a92e", "#d9ab45",
            "<rect x='44' y='39' width='9' height='4' rx='0.8' fill='#2b2f35'/><path d='M45.5 41H51.5' stroke='#e0a92e' stroke-width='1.2'/>"),
        ["monster_skull"] =
            // the great skull from the sea cave, on its stone plinth
            "<rect x='6' y='50' width='52' height='9' rx='1.5' fill='#8b8680' stroke='#5e5a55' stroke-width='1.4'/>" +
            "<path d='M10 44C6 30 12 12 32 10C52 12 58 30 54 44C52 48 48 50 44 50H20C16 50 12 48 10 44Z' fill='#e8dfc8' stroke='#8a7e62' stroke-width='1.8' stroke-linejoin='round'/>" +
            "<path d='M14 40C14 36 18 33 24 33C27 33 28 35 27 38C26 41 22 43 18 43C15.5 43 14 42 14 40Z' fill='#2b2620'/>" +
            "<path d='M50 40C50 36 46 33 40 33C37 33 36 35 37 38C38 41 42 43 46 43C48.5 43 50 42 50 40Z' fill='#2b2620'/>" +
            "<path d='M30 40L32 44L34 40Z' fill='#2b2620'/>" +
            "<g fill='#f4efe0' stroke='#8a7e62' stroke-width='1'><path d='M20 50L22 56L24 50Z'/><path d='M27 50L29 57L31 50Z'/><path d='M33 50L35 57L37 50Z'/><path d='M40 50L42 56L44 50Z'/></g>" +
            "<path d='M20 20C24 16 30 15 34 16M40 24C44 24 47 26 48 28' fill='none' stroke='#b9ad90' stroke-width='1.2' stroke-linecap='round'/>",
        ["gold_bone"] = bone("#f0c24a", "#a8801e") +
            "<path d='M44 32L45 34.4L47.4 35.4L45 36.4L44 38.8L43 36.4L40.6 35.4L43 34.4Z' fill='#fff6c8'/>",
    };

    /// <summary>The picture of a thing the camp sells, as SVG, or null if it has none.</summary>
    /// <summary>Every shop picture's markup, for the editor's icon baker (IconAtlas).</summary>
    public static System.Collections.Generic.IEnumerable<string> All()
    {
        foreach (var id in ART.Keys) yield return svg(id);
        for (int n = 0; n <= 5; n++) yield return Stars(n);
        foreach (var set in ANTIQUES)
            for (int have = 0; have < 8; have++) yield return Antique(set, have);
    }

    private static readonly string[] ANTIQUES = { "astrolabe", "medallion" };
    // drawn on the same grid as the shop's pictures, and shown a little larger
    private const string OPEN_ANTIQUE = "<svg viewBox='0 0 64 64' width='84px' height='84px'>";

    /// <summary>
    /// An antique in its three pieces, for the workbench page: the pieces in `have` (bit i for piece i) are drawn in full and
    /// the others only as the outlines of the places they belong, so the page shows which are still to be found. Null if the
    /// antique has no picture (7 is the whole antique, as the Trophy Shelf page shows it). All eight of each are baked with the rest.
    /// </summary>
    public static string Antique(string setId, int have)
    {
        have &= 7;
        if (setId == "medallion") return OPEN_ANTIQUE + Medallion.picture(have) + "</svg>";
        if (setId == "astrolabe") return OPEN_ANTIQUE + astrolabe(have) + "</svg>";
        return null;
    }

    /// <summary>The astrolabe's three pieces: each a third of the outer ring, with its studs, and of the fine ring inside it.</summary>
    private static string astrolabe(int have)
    {
        const string brass = "#d0a045", light = "#e9c873", edge = "#7d590e", stud = "#ffe29a", faint = "#b39c72";
        string F(double v) => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        // a band between two circles, from one angle to another (degrees, counted against the clock from the right)
        string band(double r0, double r1, double a0, double a1)
        {
            var d = new System.Text.StringBuilder();
            int n = (int)Math.Ceiling((a1 - a0) / 6);
            for (int i = 0; i <= n; i++)
            {
                double a = (a0 + (a1 - a0) * i / n) * Math.PI / 180;
                d.Append(i == 0 ? "M" : "L").Append(F(32 + r1 * Math.Cos(a))).Append(' ').Append(F(32 - r1 * Math.Sin(a)));
            }
            for (int i = n; i >= 0; i--)
            {
                double a = (a0 + (a1 - a0) * i / n) * Math.PI / 180;
                d.Append('L').Append(F(32 + r0 * Math.Cos(a))).Append(' ').Append(F(32 - r0 * Math.Sin(a)));
            }
            return d.Append('Z').ToString();
        }
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < 3; i++)
        {
            double start = i * 120;
            string outer = band(22.6, 28, start + 2, start + 118), inner = band(17, 19.4, start + 8, start + 117);
            if ((have & (1 << i)) == 0)
            {
                // a place still empty
                foreach (var d in new[] { inner, outer })
                    sb.Append($"<path d='{d}' fill='{faint}' opacity='0.2'/><path d='{d}' fill='none' stroke='{faint}' stroke-width='1.1' stroke-linejoin='round'/>");
                continue;
            }
            sb.Append($"<path d='{inner}' fill='{brass}' stroke='{edge}' stroke-width='0.9' stroke-linejoin='round'/>");
            sb.Append($"<path d='{outer}' fill='{brass}' stroke='{edge}' stroke-width='1.2' stroke-linejoin='round'/>");
            sb.Append($"<path d='{band(25.7, 26.7, start + 5, start + 115)}' fill='{light}'/>");
            for (int k = 0; k < 3; k++)
            {
                double a = (start + 14.3 + k * 31.5) * Math.PI / 180, x = 32 + 25.3 * Math.Cos(a), y = 32 - 25.3 * Math.Sin(a);
                sb.Append($"<path d='M{F(x)} {F(y - 2.7)}L{F(x + 2.7)} {F(y)}L{F(x)} {F(y + 2.7)}L{F(x - 2.7)} {F(y)}Z' fill='{stud}' stroke='{edge}' stroke-width='0.7' stroke-linejoin='round'/>");
            }
        }
        return sb.ToString();
    }

    /// <summary>Five stars in a row, `n` of them filled, drawn (the fonts have no star); baked with the rest.</summary>
    public static string Stars(int n)
    {
        var sb = new System.Text.StringBuilder("<svg viewBox='0 0 100 20' width='100px' height='20px'>");
        for (int i = 0; i < 5; i++)
        {
            double cx = 10 + i * 20, cy = 10.6;
            sb.Append("<path d='");
            for (int k = 0; k < 10; k++)
            {
                double r = k % 2 == 0 ? 9 : 3.8, a = -Math.PI / 2 + k * Math.PI / 5;
                sb.Append(k == 0 ? "M" : "L").Append((cx + Math.Cos(a) * r).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture))
                    .Append(' ').Append((cy + Math.Sin(a) * r).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
            }
            sb.Append(i < n ? "Z' fill='#f2c230' stroke='#a07d1f' stroke-width='1.2' stroke-linejoin='round'/>" : "Z' fill='none' stroke='#b39c72' stroke-width='1.2' stroke-linejoin='round'/>");
        }
        return sb.Append("</svg>").ToString();
    }

    public static string svg(string id) => id != null && ART.TryGetValue(id, out var body) ? OPEN + body + "</svg>" : null;
}
