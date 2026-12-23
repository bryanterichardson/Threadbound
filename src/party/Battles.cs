using System;
using System.Linq;
namespace Threadbound {
    // IDs are local to this protocol. Never load a scene or gate supplied as text by a peer.
    public sealed class Battle {
        public readonly string Room,Win,Start,Label;
        public readonly byte Id;
        Battle(int id,string room,string win,string start="",string label="Boss"){
            Id=(byte)id;Room=room;Win=win;Start=start;Label=label;
        }
        static readonly Battle[] known={
            null,
            new Battle(1,"Tut_03","defeatedMossMother","encounteredMossMother","Moss Mother"),
            new Battle(2,"Bone_05","defeatedBellBeast","encounteredBellBeast","Bell Beast"),
            new Battle(3,"Mosstown_02","hasNeedleThrow","","Silk Spear"),
            new Battle(4,"Bone_East_12","defeatedLace1","encounteredLace1","Lace"),
            new Battle(5,"Cog_Dancers","defeatedCogworkDancers","encounteredCogworkDancers","Cogwork Dancers"),
            new Battle(6,"Coral_Judge_Arena","defeatedLastJudge","encounteredLastJudge","Last Judge"),
            new Battle(7,"Bone_East_08","defeatedSongGolem","encounteredSongGolem","Fourth Chorus"),
            new Battle(8,"Bone_East_08","defeatedBoneFlyerGiantGolemScene"),
            new Battle(9,"Bone_East_18b","defeatedAntTrapper","encounteredAntTrapper"),
            new Battle(10,"Bone_15","skullKingDefeated"),
            new Battle(11,"Bonetown","DefeatedBonetownBoss","EncounteredBonetownBoss"),
            new Battle(12,"Ant_19","defeatedBoneFlyerGiant"),
            new Battle(13,"Belltown_08","defeatedWispPyreEffigy"),
            new Battle(14,"Belltown_Shrine","spinnerDefeated","encounteredSpinner"),
            new Battle(15,"Dock_09","defeatedDockForemen","encounteredDockForemen"),
            new Battle(16,"Greymoor_05","defeatedVampireGnatBoss","encounteredVampireGnatBoss"),
            new Battle(17,"Greymoor_08","defeatedVampireGnatBoss","encounteredVampireGnatBoss"),
            new Battle(18,"Room_CrowCourt_02","defeatedCrowCourt","encounteredCrowCourt"),
            new Battle(19,"Shellwood_18","defeatedSplinterQueen","encounteredSplinterQueen"),
            new Battle(20,"Shellwood_22","defeatedSeth","encounteredSeth"),
            new Battle(21,"Dust_Chef","defeatedRoachkeeperChef"),
            new Battle(22,"Organ_01","defeatedPhantom","encounteredPhantom"),
            new Battle(23,"Coral_11","defeatedCoralDrillers","encounteredCoralDrillers"),
            new Battle(24,"Coral_27","defeatedCoralDrillerSolo","encounteredCoralDrillerSolo"),
            new Battle(25,"Coral_29","defeatedZapCoreEnemy"),
            new Battle(26,"Coral_39","defeatedGreyWarrior"),
            new Battle(27,"Slab_10b","defeatedFirstWeaver","encounteredFirstWeaver"),
            new Battle(28,"Slab_16b","defeatedBroodMother"),
            new Battle(29,"Peak_07","defeatedBroodMother"),
            new Battle(30,"Library_13","defeatedTrobbio","encounteredTrobbio"),
            new Battle(31,"Library_13","defeatedTormentedTrobbio","encounteredTormentedTrobbio"),
            new Battle(32,"Song_Tower_01","defeatedLaceTower","encounteredLaceTower"),
            new Battle(33,"Hang_07","defeatedSongChevalierBoss","encounteredSongChevalierBoss"),
            new Battle(34,"Hang_17b","defeatedSongChevalierBoss","encounteredSongChevalierBoss"),
            new Battle(35,"Song_02","defeatedSongChevalierBoss","encounteredSongChevalierBoss"),
            new Battle(36,"Song_04","defeatedSongChevalierBoss","encounteredSongChevalierBoss"),
            new Battle(37,"Song_25","defeatedSongChevalierBoss","encounteredSongChevalierBoss"),
            new Battle(38,"Song_27","defeatedSongChevalierBoss","encounteredSongChevalierBoss"),
            new Battle(39,"Clover_10","defeatedCloverDancers","encounteredCloverDancers"),
            new Battle(40,"Clover_19","defeatedWhiteCloverstag","encounteredWhiteCloverstag"),
            new Battle(41,"Bay_01","defeatedBayTownAssault"),
            new Battle(42,"Bay_Cave_10","defeatedBlueAngel","encounteredBlueAngel"),
            new Battle(43,"Bay_Cave_11","defeatedKelpPirateCrew","encounteredKelpPirateCrew"),
            new Battle(44,"Bay_Island_Pillars","defeatedBayGull"),
            new Battle(45,"Shadow_18","DefeatedSwampShaman"),
            new Battle(46,"Ward_02","wardBossDefeated","wardBossEncountered"),
            new Battle(47,"Coral_33","garmondBlackThreadDefeated"),
            new Battle(48,"Bellshrine","bellShrineBoneForest"),
            new Battle(49,"Bellshrine_02","bellShrineGreymoor"),
            new Battle(50,"Bellshrine_03","bellShrineShellwood"),
            new Battle(51,"Bellshrine_05","bellShrineWilds"),
            new Battle(52,"Bellshrine_Enclave","bellShrineEnclave"),
            new Battle(53,"Bay_Fort_08","bayFort08_battleCompleted"),
            new Battle(54,"Bay_Treasure_Island","defeatedBayTownAssault"),
        };
        // Bone_East_12 has a long approach. CamLock Battle reaches beyond
        // both gates (x=77.4 and 110.6) so it cannot certify entry.
        public static bool InsideFirstLace(float x,float y){
            return x>77.4f && x<110.6f && y>3 && y<33;
        }
        public static Battle Get(byte id){return id<known.Length?known[id]:null;}
        public static Battle[] ForRoom(string room){return known.Where(x=>x!=null && x.Id!=3 && x.Room==room).ToArray();}
        public static byte Key(Member p){
            var id=p.S.BattleId;
            if(id==0 && (p.Room==Party.Arena || p.Room=="Bone_05"))id=Encounter.At(p.Room);
            var spec=Get(id);
            return spec!=null && id!=3 && spec.Room==p.Room?id:(byte)0;
        }
        public static bool Cleared(Member p){
            byte id=Key(p);
            return id!=0 && (p.S.Ended || Encounter.Done(id,p.S.Flags));
        }
        public static bool Active(Member p){
            return p.S.Engaged && Key(p)!=0 && !Cleared(p) && p.S.Inside &&
                (p.S.Standing || p.S.Mode==Mode.Watching);
        }
        public static bool Inside(Member p,byte id){return id!=0 && Key(p)==id && p.S.Inside;}
        static readonly string[] gates={null,"left1","right1","top1","bot1","left2","right2","top2","bot2","left3","right3","top3","bot3"};
        public static byte Door(string name){int index=Array.IndexOf(gates,name);return index>0?(byte)index:(byte)0;}
        public static string Gate(byte door){return door<gates.Length?gates[door]:null;}
        public static bool CanJoin(Member p,Member lead){
            byte id=Key(lead);
            if(id==0 || p.S.Unmapped || p.S.Act==0 || p.S.Act!=lead.S.Act || p.S.Restricted || lead.S.Restricted)return false;
            if(p.Room==lead.Room)return Key(p)==id && !Cleared(p);
            if(p.S.Engaged || Encounter.Done(id,p.S.Flags))return false;
            if(id<=2 && p.S.Act==1 && Party.Origin(p.Room))return true;
            return Gate(lead.S.Door)!=null && Gate(p.S.Door)!=null;
        }
    }
}
