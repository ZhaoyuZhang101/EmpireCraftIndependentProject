"""Tailoring for ordinary townspeople in the game's registered cultures.

Dimensions are metres. Palette order is tunic, alternate tunic, outer cloth,
border, light cloth and trousers. Huaxia keeps the original Pingmin costume.
"""

OUTFITS = {}
MAIN, SECOND, EDGE, LINEN, TROUSER = -1, -2, -3, -4, -5
SKIN, HAIR, LEATHER = 2, 5, 21
LIGHT, MIXED, WARM, DEEP = (0,1,2,3), (0,2,4,22), (2,3,4,22), (4,22,23,24)


def outfit(name, colors, skins, leg, hem, flare, cut, cuff, sleeve_end):
    def register(sew):
        OUTFITS[name] = (colors,skins,leg,hem,flare,cut,cuff,sleeve_end,sew)
        return sew
    return register


@outfit("Neutral","a89877 88998a 727b70 c6b995 d6c8aa 695e56",MIXED,"pants",.76,.186,"straight",.066,.93)
def neutral(w):
    w.hat([(.01,.106,.102),(.035,.109,.102),(.085,.072,.074),(.092,.025,.026)],[SECOND,MAIN,MAIN])
    w.sash(.994,.049,LEATHER)
    w.strap(.01,1.378,.01,1.25,.022,LINEN)
    w.pouch(-1)


@outfit("Aosong","a5a178 908663 334967 d0b57b e5dac1 5b615c",MIXED,"pants",.854,.184,"split",.076,1.08)
def aosong(w):
    # Field engineer of the transmigrant settlements: rolled brim, canvas
    # overshirt, shoulder bag and two gusseted pockets.
    w.hat([(.028,.208,.171),(.042,.214,.176),(.066,.103,.105),(.14,.089,.089),(.15,.057,.058)],
          [SECOND,EDGE,MAIN,MAIN])
    w.strap(-.125,1.34,.137,.941,.046,SECOND)
    for x in [-.083,.083]:
        w.box(x,1.22,.108,.076,.070,.024,SECOND)
        w.box(x,1.25,.123,.081,.021,.016,EDGE)
    w.sash(.99,.038,LEATHER)
    w.pouch(1,.135,False)


@outfit("Arab","e5d7b6 c8b993 987a59 a66045 f1e4c8 958576",WARM,"pants",.325,.213,"split",.070,.824)
def arab(w):
    w.headcloth(.315,.122,42,LINEN)
    w.hat([(.003,.112,.111),(.034,.116,.116),(.049,.117,.115),(.077,.098,.104),(.091,.060,.068)],
          [LINEN,HAIR,LINEN,LINEN])
    w.strap(-.018,1.38,-.018,1.15,.027,SECOND)
    w.sash(.984,.045,SECOND)
    w.pouch(-1)


@outfit("Aztec","cbc099 b69468 467d7b d29440 ead6a4 a08260",WARM,"bare",.620,.204,"wrap",.070,1.165)
def aztec(w):
    w.mantle(.52,.247,55,.117,LINEN)
    w.strap(-.132,1.362,.139,.889,.105,SECOND)
    w.strap(-.110,1.354,.153,.904,.020,EDGE,.007)
    w.hat([(-.018,.090,.101),(.022,.094,.107)],[SECOND])
    w.leaf((-.068,1.616,-.057),(-.185,1.55,-.082),.032,EDGE)
    w.sash(.973,.057,SECOND)
    w.pouch(-1)


@outfit("Bantu","bd693e 9b6647 405e86 e2bf76 e3cf9a 644c42",DEEP,"bare",.459,.235,"wrap",.082,1.135)
def bantu(w):
    w.hat([(-.012,.104,.108),(.025,.128,.12),(.068,.138,.128,-.013),(.115,.108,.106,-.028),
           (.155,.074,.072,-.04),(.164,.025,.03,-.036)],[SECOND,EDGE,SECOND,MAIN,SECOND])
    w.strap(-.128,1.363,.125,.960,.132,SECOND)
    w.strap(-.103,1.353,.147,.968,.020,EDGE,.007)
    w.sash(.949,.089,SECOND,.040)
    w.panel([(-.154,.958),(-.061,.958),(-.088,.561),(-.170,.636)],LINEN)


@outfit("China","65878a 7d8590 465e67 bac2b4 e0d8bd 53606c",MIXED,"pants",.882,.176,"straight",.061,.83)
def china(w):
    # The rule file defines modern China separately from Huaxia.
    w.hat([(-.009,.102,.100),(.026,.117,.109),(.072,.100,.097),(.077,.075,.079)],[SECOND,MAIN,MAIN],10)
    w.box(0,1.606,.107,.156,.018,.096,SECOND,242)
    w.sash(1.363,.032,SECOND)
    w.strap(.003,1.365,.003,.907,.013,SECOND)
    for x in [-.082,.082]:
        w.box(x,1.219,.107,.069,.070,.018,MAIN)
        w.box(x,1.25,.120,.073,.021,.012,SECOND)
    w.pouch(-1)


@outfit("Corporate","415364 556276 263b50 55b9c2 e3ddc8 3e4754",MIXED,"pants",.856,.182,"tails",.059,.841)
def corporate(w):
    w.panel([(-.078,1.377),(.079,1.377),(.006,1.103)],LINEN)
    w.strap(.002,1.352,.010,1.125,.032,EDGE,.014)
    for s in [-1,1]:
        w.panel([(s*.055,1.385),(s*.145,1.32),(s*.093,1.267),(s*.105,1.24),(s*.007,1.104)],SECOND,.013)
    w.box(.086,1.24,.123,.060,.019,.013,EDGE)
    # Optional handled sample case follows the palm in the original work clip.
    w.box(.265,.612,.018,.071,.196,.246,SECOND,32,True)
    w.box(.265,.721,.018,.030,.045,.095,LEATHER,32,True)


@outfit("Egypt","e4d4aa d7bd88 388a90 d0a449 f2e7c8 967954",WARM,"bare",.609,.224,"point",.066,1.197)
def egypt(w):
    w.hat([(.013,.100,.114),(.034,.103,.116),(.071,.089,.099),(.08,.057,.064)],[EDGE,LINEN,LINEN])
    w.headcloth(.189,.107,68,LINEN)
    w.mantle(.092,.209,0,0,SECOND)
    w.sash(1.00,.084,EDGE)
    w.panel([(-.080,.989),(.094,.984),(.137,.654),(.007,.560),(-.103,.650)],LINEN,.009)
    w.strap(.077,.971,-.047,.619,.021,EDGE,.012)


@outfit("ElfFancy","658b70 738f87 38695d c5ba78 d3d7bc 536358",LIGHT,"boots",.576,.202,"petal",.079,.873)
def elf(w):
    w.mantle(.41,.224,46,0,SECOND)
    for s in [-1,1]:
        w.leaf((s*.064,1.522,.004),(s*.188,1.666,-.030),.030,SKIN)
        w.leaf((s*.049,1.616,.075),(s*.114,1.728,-.012),.024,EDGE)
        w.leaf((s*.106,1.351,.060),(s*.263,1.205,-.027),.050,SECOND,18)
    w.hat([(-.003,.092,.106),(.016,.094,.106)],[EDGE])
    w.strap(-.13,1.344,.116,.997,.041,EDGE)
    w.pouch(1)


@outfit("Emperor","895777 765a7b 543c68 d9b263 e2cfa9 554758",MIXED,"boots",.410,.226,"tails",.079,.85)
def emperor(w):
    w.hat([(.004,.112,.109),(.039,.117,.112),(.106,.104,.100),(.116,.089,.085)],
          [EDGE,SECOND,EDGE],8)
    w.mantle(.29,.267,38,0,SECOND)
    for s in [-1,1]:
        w.strap(s*.108,1.362,s*.094,.580,.057,EDGE)
        w.strap(s*.106,1.35,s*.093,.599,.024,SECOND,.011)
    w.sash(.977,.063,EDGE)
    w.box(0,1.006,.135,.05,.042,.026,SECOND,19)


@outfit("Frankish","64799b 7d7998 854d4a d4b275 d6c6a6 6e6051",LIGHT,"pants",.619,.206,"point",.074,.923)
def frankish(w):
    w.headcloth(.189,.096,55,LINEN)
    w.hat([(.024,.105,.115),(.042,.129,.122,-.013),(.069,.118,.113,-.024),(.088,.055,.062,-.026)],
          [EDGE,SECOND,SECOND])
    w.mantle(.312,.231,50,0,MAIN)
    w.strap(.105,1.331,-.113,.981,.044,EDGE)
    w.sash(.963,.052,LEATHER)
    w.pouch(-1)


@outfit("Germanic","998269 b29771 73685b b89058 d9bf93 80664d",LIGHT,"pants",.735,.197,"split",.078,1.069)
def germanic(w):
    w.mantle(.477,.267,85,-.113,SECOND)
    w.headcloth(.189,.092,85,HAIR)
    w.leaf((-.081,1.548,-.027),(-.103,1.319,.002),.029,HAIR)
    w.strap(.129,1.347,-.111,.986,.065,LEATHER)
    w.sash(.968,.061,LEATHER)
    w.box(.117,1.316,.102,.043,.050,.024,EDGE)
    w.pouch(-1)


@outfit("India","dcaf63 d29663 9e514b d3ae62 eadabd 9f8e70",WARM,"bare",.474,.213,"split",.070,1.114)
def india(w):
    w.hat([(.000,.111,.11),(.030,.133,.127,-.012),(.063,.128,.122,.005),(.089,.124,.116,-.005),
           (.120,.095,.09,.018),(.138,.055,.059,.023)],[LINEN,EDGE,LINEN,MAIN,LINEN])
    w.leaf((-.092,1.657,-.045),(-.125,1.387,-.075),.043,LINEN)
    w.strap(-.119,1.382,.126,.962,.100,SECOND)
    w.sash(.971,.075,LINEN,.036)
    for x in [-.062,0,.062]:
        w.strap(x,.958,x*.41,.51,.024,LINEN,.006)


@outfit("Japan","546d86 687f83 373e56 bf9973 ded1b3 565866",MIXED,"pants",.665,.199,"wrap",.102,.964)
def japan(w):
    w.hat([(-.008,.095,.108),(.026,.097,.11)],[LINEN])
    w.leaf((.068,1.611,-.065),(.166,1.553,-.101),.031,LINEN)
    for s in [-1,1]:
        arm = 24 if s < 0 else 29
        w.box(s*.203,1.082,-.039,.143,.237,.188,MAIN,arm)
        w.box(s*.203,.976,-.037,.145,.026,.190,SECOND,arm)
    w.strap(-.093,1.38,.107,1.004,.047,LINEN)
    w.strap(.096,1.381,-.04,1.189,.044,SECOND,.009)
    w.sash(.961,.113,SECOND)
    w.box(0,1.028,-.143,.129,.107,.063,EDGE,19)


@outfit("Kosher","bdbaa8 a0a597 73849a 435775 e8dcc0 8a7c65",MIXED,"pants",.510,.203,"straight",.066,.854)
def kosher(w):
    w.hat([(.029,.089,.092),(.050,.092,.094),(.076,.072,.076),(.085,.031,.037)],[EDGE,SECOND,SECOND])
    w.mantle(.255,.214,47,.048,LINEN)
    w.strap(-.119,1.359,-.104,.776,.104,LINEN)
    for y in [.808,.841]:
        w.panel([(-.157,y),(-.055,y),(-.055,y+.016),(-.157,y+.016)],EDGE,.012)
    for x in [-.14,-.106,-.074]:
        w.leaf((x,.782,.114),(x-.008,.704,.117),.008,LINEN,20)
    w.sash(.978,.041,SECOND)


@outfit("Manzhou","92755a 796963 754851 c39b5a d0b68a 55464b",MIXED,"boots",.448,.209,"split",.075,.837)
def manzhou(w):
    w.hat([(-.013,.121,.122),(.037,.126,.124),(.055,.120,.116),(.107,.092,.09),(.141,.033,.038)],
          [SECOND,EDGE,MAIN,MAIN],10)
    w.leaf((.013,1.73,-.025),(.094,1.623,-.070),.026,SECOND)
    w.strap(-.052,1.379,.128,1.198,.039,EDGE)
    w.strap(.129,1.204,.131,.659,.033,SECOND)
    w.sash(.966,.066,SECOND)
    w.pouch(1)


@outfit("Ojibwe","668789 7b8070 8e574e d2ad71 d8c79e 776a5b",WARM,"pants",.706,.194,"straight",.071,.919)
def ojibwe(w):
    w.headcloth(.207,.096,69,HAIR)
    for s in [-1,1]:
        w.leaf((s*.084,1.549,-.022),(s*.111,1.285,.035),.028,HAIR)
    w.hat([(-.007,.093,.104),(.021,.096,.106)],[SECOND])
    w.mantle(.52,.244,73,.107,MAIN)
    w.strap(.123,1.354,-.143,.929,.083,SECOND)
    w.strap(.119,1.342,-.140,.944,.023,EDGE,.009)
    w.pouch(-1,.154,False)


@outfit("Persepolis","a8839a 88809d 785275 c5ac69 daccab 657889",MIXED,"pants",.548,.222,"point",.079,.849)
def persian(w):
    w.hat([(-.008,.102,.111),(.034,.112,.114),(.108,.094,.096),(.176,.063,.063,0,.026),
           (.192,.023,.03,0,.070)],[EDGE,SECOND,SECOND,MAIN],10)
    w.strap(-.107,1.371,.127,.975,.062,SECOND)
    w.sash(.967,.090,EDGE)
    for x in [-.104,-.053,.053,.104]:
        w.strap(x,.935,x*1.24,.615,.017,SECOND)
    w.pouch(1)


@outfit("Roma","d8c7a2 c2b18c 9d514b ad844a e8d9bc 89795e",MIXED,"bare",.639,.206,"straight",.089,1.113)
def roma(w):
    for s in [-1,1]:
        w.strap(s*.088,1.368,s*.086,.669,.034,SECOND)
    w.mantle(.365,.229,78,-.080,LINEN)
    w.strap(.141,1.36,-.139,1.014,.090,LINEN,.009)
    w.sash(.968,.039,LEATHER)
    w.pouch(1)


@outfit("Shanhai","729691 648476 486e74 b9aa68 c8caa3 63756e",MIXED,"boots",.451,.237,"petal",.095,.897)
def shanhai(w):
    w.hat([(.002,.10,.103),(.03,.101,.107),(.081,.064,.074)],[EDGE,SECOND],8)
    for s in [-1,1]:
        w.leaf((s*.057,1.65,-.018),(s*.107,1.789,-.043),.030,EDGE)
        w.leaf((s*.090,1.717,-.030),(s*.174,1.756,-.028),.020,EDGE)
        w.leaf((s*.115,1.349,.048),(s*.262,1.263,-.064),.054,LINEN,18)
    w.mantle(.275,.25,40,0,SECOND)
    w.strap(-.121,1.344,.115,.973,.066,LINEN)
    w.sash(.949,.078,EDGE)


@outfit("Slavonic","cbbca2 a4a795 8b5250 b85e4e e3d6bb 746854",LIGHT,"boots",.693,.199,"split",.076,.870)
def slavonic(w):
    w.hat([(-.007,.116,.118),(.051,.119,.12),(.079,.097,.10),(.129,.045,.048),(.137,.018,.025)],
          [SECOND,MAIN,MAIN,MAIN])
    w.strap(-.058,1.379,-.058,1.170,.051,EDGE)
    w.sash(.953,.067,EDGE,.020)
    w.leaf((.086,.979,.102),(.126,.741,.157),.030,EDGE,20)
    w.leaf((.081,.968,.109),(.063,.796,.165),.021,SECOND,20)
    w.pouch(-1)


@outfit("Swahili","e2d5b5 c2c5b0 927567 b19a5f eae0c6 928774",DEEP,"pants",.306,.196,"straight",.066,.835)
def swahili(w):
    w.hat([(.005,.102,.106),(.03,.105,.109),(.078,.101,.105),(.089,.093,.096)],[EDGE,LINEN,EDGE])
    for s in [-1,1]:
        w.strap(s*.054,1.367,s*.023,1.273,.019,SECOND)
        w.strap(s*.022,1.273,s*.014,1.13,.013,EDGE)
    w.strap(0,1.267,0,1.088,.014,SECOND)
    w.pouch(-1)


@outfit("Viking","648390 787e84 825c4c caad77 ccc0a0 776556",LIGHT,"boots",.652,.209,"split",.073,.875)
def viking(w):
    w.hat([(-.006,.103,.109),(.042,.109,.111),(.085,.092,.093),(.128,.064,.065,-.028,-.014),
           (.115,.029,.035,-.075,-.036)],[LINEN,SECOND,SECOND,SECOND])
    w.mantle(.505,.269,51,-.086,SECOND)
    w.box(.136,1.287,.113,.051,.048,.024,EDGE)
    w.sash(.967,.054,LEATHER)
    w.pouch(1,.118,False)


@outfit("Western","75849d 787a99 655773 c3aa73 d5c6b0 655d6e",MIXED,"boots",.535,.23,"tails",.096,.878)
def western(w):
    w.hat([(.001,.181,.164),(.018,.186,.168),(.056,.106,.11),(.145,.072,.073,-.010),
           (.223,.042,.047,-.044),(.244,.009,.014,-.110,-.02)],[EDGE,SECOND,SECOND,MAIN,MAIN],10)
    w.mantle(.32,.234,53,0,SECOND)
    w.strap(-.125,1.34,.144,.942,.057,LEATHER)
    w.sash(.960,.059,EDGE)
    w.pouch(1,.145,False)


@outfit("Xizang","986b5c 896f62 725444 d4b57a cbc095 6f5c53",WARM,"boots",.475,.238,"wrap",.095,(.842,1.108))
def xizang(w):
    w.hat([(.002,.123,.126),(.058,.127,.131),(.084,.105,.104),(.107,.071,.073)],[LINEN,SECOND,MAIN],10)
    w.strap(-.142,1.356,.148,.962,.139,SECOND)
    w.mantle(.245,.24,80,.103,LINEN)
    w.sash(.929,.104,EDGE,-.021)
    w.panel([(.041,.934),(.119,.942),(.154,.650),(.079,.692)],SECOND,.009)
    w.pouch(-1)


@outfit("Youmu","67858b 6c7f76 91654b d4a95f d7c6a1 6b5c52",WARM,"boots",.539,.212,"split",.074,.83)
def youmu(w):
    w.hat([(-.005,.097,.107),(.040,.147,.14),(.058,.119,.12),(.110,.081,.083),(.162,.027,.033)],
          [SECOND,LINEN,MAIN,MAIN],8)
    w.leaf((.013,1.757,-.019),(.050,1.676,-.054),.018,EDGE)
    w.strap(-.083,1.379,.147,1.22,.031,EDGE)
    w.strap(.145,1.228,.142,.664,.026,EDGE)
    w.sash(.954,.092,SECOND)
    w.pouch(1)


@outfit("Zulu","b08656 ad7955 5a777c e1ba74 e2cda0 765d4c",DEEP,"bare",.643,.239,"petal",.072,1.191)
def zulu(w):
    w.hat([(-.007,.10,.107),(.020,.103,.109),(.055,.097,.103),(.096,.069,.073),(.106,.047,.050)],
          [EDGE,HAIR,HAIR,HAIR])
    w.mantle(.137,.219,0,0,SECOND)
    w.panel([(-.098,1.347),(.099,1.347),(.069,1.209),(0,1.148),(-.071,1.207)],LINEN,.014)
    w.panel([(-.059,1.304),(.059,1.304),(0,1.212)],SECOND,.022)
    w.sash(.960,.080,LEATHER)
    for x in [-.116,-.057,0,.057,.116]:
        w.leaf((x,.934,.125),(x*1.26,.584+abs(x)*.34,.173),.034,EDGE if x==0 else SECOND,20)
