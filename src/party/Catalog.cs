using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace Threadbound {
    sealed class Catalog {
        sealed class Fact {
            public string Name;
            public Func<PlayerData,bool> Has;
            public Action<PlayerData> Grant;
        }
        readonly List<Fact> facts=new List<Fact>();
        // Only routine hand-ins can bypass story review. A quest that cancels
        // another outcome must stay under review in both directions.
        static HashSet<string> SharedTurnIns(FullQuestBase[] quests){
            var shared=new HashSet<string>(StringComparer.Ordinal);
            var cancel=HarmonyLib.AccessTools.Field(typeof(FullQuestBase),"cancelIfIncomplete");
            var previous=HarmonyLib.AccessTools.Field(typeof(FullQuestBase),"previousQuestStep");
            if(cancel==null || cancel.FieldType!=typeof(FullQuestBase[]))return shared;
            var choices=new HashSet<FullQuestBase>();
            foreach(var q in quests){
                var others=(FullQuestBase[])cancel.GetValue(q);
                if(others==null || others.Length==0)continue;
                choices.Add(q);
                foreach(var other in others)choices.Add(other);
            }
            foreach(var q in quests){
                if(choices.Contains(q) || !q.ConsumeTargetIfApplicable || q.QuestType==null || q.Targets==null)continue;
                string kind=q.QuestType.name;
                bool items=kind=="Gather" || kind=="Hunt" || kind=="Grand Hunt";
                if(!(items && q.Targets.Any(t=>t.Count>0 && t.Counter is CollectableItem)) &&
                   !(kind=="Donate" && q.Targets.Any(t=>t.Count>0 && t.Counter is QuestTargetCurrency &&
                       ((QuestTargetCurrency)t.Counter).CurrencyType==CurrencyType.Money)))continue;
                shared.Add("quest/"+q.name);
                // The game silently completes a preceding step on turn-in.
                var pre=previous==null?null:previous.GetValue(q) as FullQuestBase;
                if(pre!=null && pre.QuestType==q.QuestType && !choices.Contains(pre))shared.Add("quest/"+pre.name);
            }
            return shared;
        }
        // This unique reward is proof of a previous hand-in. Never replay the
        // quest, spend flowers or infer completion from a depleted inventory.
        public int MissingPollip(byte[] saved){
            var quest=QuestManager.GetQuest("Shell Flowers");
            if(quest==null || quest.RewardItem==null || quest.RewardItem.name!="Poison Pouch")return -1;
            int pouch=facts.FindIndex(f=>f.Name=="tool/Poison Pouch");
            int pollip=facts.FindIndex(f=>f.Name=="quest/Shell Flowers");
            if(pouch<0 || pollip<0 || (Review[pollip/8]&(1<<(pollip%8)))!=0)return -1;
            return (saved[pouch/8]&(1<<(pouch%8)))!=0 && (saved[pollip/8]&(1<<(pollip%8)))==0?pollip:-1;
        }
        // Only native quest-limited inventory items from shared hand-ins.
        // A quest asking for three ordinary items doesn't limit their other uses.
        static Dictionary<string,int> QuestStacks(FullQuestBase[] quests,HashSet<string> shared){
            var limits=new Dictionary<string,int>(StringComparer.Ordinal);
            foreach(var q in quests){
                if(!shared.Contains("quest/"+q.name) || !q.ConsumeTargetIfApplicable || q.Targets==null)continue;
                foreach(var t in q.Targets){
                    var item=t.Counter as CollectableItemBasic;
                    if(item==null || t.Count<=1 || item.UseQuestForCap!=q)continue;
                    limits[item.name]=t.Count;
                }
            }
            return limits;
        }
        public readonly uint Schema,SessionSchema;
        public readonly byte[] Review;
        public string NameAt(int index){return facts[index].Name;}
        void Track(string name,Func<PlayerData,bool> has,Action<PlayerData> grant){
            if(!facts.Any(t=>t.Name==name))facts.Add(new Fact{Name=name,Has=has,Grant=grant});
        }
        void Rank(string key,int limit,Func<PlayerData,int> read,Action<PlayerData,int> set){
            for(int i=1;i<=limit;i++){
                int n=i; Track(key+n,p=>read(p)>=n,p=>set(p,n));
            }
        }
        // A pickup has a persistent identity. Two players in different rooms can
        // contribute different pieces even if both started on the same count.
        static void Piece(PlayerData p,bool mask){
            if(mask){
                if(++p.heartPieces>=4){
                    p.heartPieces-=4;
                    HeroController.instance.AddToMaxHealth(1);
                    EventRegister.SendEvent("MAX HP UP");
                }
            }else if(++p.silkSpoolParts>=2){
                p.silkSpoolParts-=2;
                HeroController.instance.AddToMaxSilk(1);
                EventRegister.SendEvent("SPOOL MAX UP");
            }
        }
        void ShopPiece(string name,bool mask){
            var field=typeof(PlayerData).GetField(name);
            Track("shop/"+name,p=>(bool)field.GetValue(p),p=>{
                field.SetValue(p,true);Piece(p,mask);
            });
        }
        // The purchase flag is the receipt, even after the player consumes the item.
        // Only personal stacks need a copy. The bank already mirrors keys and currency.
        void ShopCopy(string name,string item){
            var field=typeof(PlayerData).GetField(name);
            if(field==null || field.FieldType!=typeof(bool))throw new InvalidOperationException(name);
            Track("shop/"+name,p=>(bool)field.GetValue(p),p=>{
                var record=p.Collectables.GetData(item);
                record.Amount=checked(record.Amount+1);
                p.Collectables.SetData(item,record);
                field.SetValue(p,true);
                CollectableItemManager.IncrementVersion();
            });
        }
        public bool Shares(string name){
            return !String.IsNullOrEmpty(name) && facts.Any(f=>f.Name==name ||
                f.Name=="shop/"+name || f.Name=="world/"+name);
        }
        void Pickup(string scene,bool mask){
            string key=mask?(scene=="Bone_East_LavaChallenge"?"Heart Piece (1)":"Heart Piece"):"Silk Spool";
            Track((mask?"mask/":"spool/")+scene,p=>SceneData.instance.PersistentBools.GetValueOrDefault(scene,key),p=>{
                var data=new PersistentItemData<bool>{ID=key,SceneName=scene,Value=true};
                SceneData.instance.PersistentBools.SetValue(data);
                if(scene==Readout.Room){
                    foreach(var item in UnityEngine.Object.FindObjectsByType<PersistentBoolItem>(FindObjectsSortMode.None)){
                        if(item.GetSceneName()!=scene || item.GetId()!=key)continue;
                        item.ItemData.Value=true;
                        item.gameObject.SetActive(false);
                    }
                }
                Piece(p,mask);
            });
        }
        readonly int originalSize;
        readonly uint originalSchema;
        static uint Hash(uint prior,string name){
            foreach(char c in name+"\n")prior=unchecked((prior^c)*16777619);
            return prior;
        }
        readonly int previousSize;
        readonly uint previousSchema;
        uint WithPool(){
            uint hash=facts.Aggregate(2166136261u,(prior,f)=>Hash(prior,f.Name));
            foreach(string item in Funds.SaveItems)hash=Hash(hash,"pool/"+item);
            return hash;
        }
        public bool Upgrade(Progress old){
            bool legacy=old.Schema==3850657203u && old.Schema==originalSchema && originalSize==435;
            bool previous=old.Schema==2155935158u && old.Schema==previousSchema && previousSize==556;
            if(!legacy && !previous)return false;
            int count=legacy?originalSize:previousSize;
            if(old.Bits.Length!=(count+7)/8 || (old.Bits[count/8]>>(count%8))!=0)return false;
            Array.Resize(ref old.Bits,Review.Length);old.Schema=Schema;return true;
        }
        public void HideNewFacts(byte[] data){
            // A matching old guest can have local purchases the old host never saw.
            // Validate the entire old prefix first, then contribute those receipts.
            for(int i=previousSize;i<facts.Count;i++)data[i/8]&=(byte)~(1<<(i%8));
        }
        readonly Dictionary<string,PersistentBoolItem> loaded=new Dictionary<string,PersistentBoolItem>();
        int handle=-1;
        PersistentBoolItem Find(string scene,string key){
            if(Readout.Room!=scene)return null;
            int h=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
            if(handle!=h){
                handle=h;loaded.Clear();
                foreach(var x in UnityEngine.Object.FindObjectsByType<PersistentBoolItem>(FindObjectsSortMode.None))
                    if(x.ItemData!=null && x.GetSceneName()==scene && !x.GetIsSemiPersistent() && !String.IsNullOrEmpty(x.GetId()))loaded[x.GetId()]=x;
            }
            PersistentBoolItem result;return loaded.TryGetValue(key,out result)?result:null;
        }
        void Passage(string scene,string key){
            Track("passage/"+scene+"/"+key,p=>{
                if(SceneData.instance.PersistentBools.GetValueOrDefault(scene,key))return true;
                var x=Find(scene,key);
                if(x==null || !x.GetCurrentValue())return false;
                x.SaveState();
                return SceneData.instance.PersistentBools.GetValueOrDefault(scene,key);
            },p=>{
                SceneData.instance.PersistentBools.SetValue(new PersistentItemData<bool>{ID=key,SceneName=scene,Value=true});
                var x=Find(scene,key);
                if(x==null)return;
                x.SetValueOverride(true);
                if(x.GetComponent<Lever_tk2d>()!=null){
                    var field=HarmonyLib.AccessTools.Field(typeof(PersistentItem<bool>),"OnSetSaveState");
                    var apply=field==null?null:field.GetValue(x) as Delegate;
                    if(apply!=null)apply.DynamicInvoke(true);
                }
            });
        }
        void Flags(string names,bool review){
            foreach(string name in names.Split((char[])null,StringSplitOptions.RemoveEmptyEntries)){
                var field=typeof(PlayerData).GetField(name);
                if(field!=null && !field.IsStatic && field.FieldType==typeof(bool))
                    Track((review?"story/":"world/")+name,p=>(bool)field.GetValue(p),p=>field.SetValue(p,true));
            }
        }
        public Catalog(){
            foreach(string scene in "Bone_East_20 Bone_East_LavaChallenge Coral_19b Crawl_02 Dock_08 Library_05 Peak_04c Peak_06 Shadow_13 Shellwood_14 Slab_17 Song_09 Weave_05b Wisp_07".Split(' '))Pickup(scene,true);
            foreach(string scene in "Arborium_09 Bone_11b Bone_18 Bone_East_13 Cog_07 Dock_03c Greymoor_02 Hang_03_top Library_11b Peak_01 Song_19_entrance Under_10 Ward_01 Weave_11".Split(' '))Pickup(scene,false);
            ShopPiece("PurchasedBonebottomHeartPiece",true);
            ShopPiece("PurchasedBelltownShellFragment",true);
            ShopPiece("PurchasedBelltownSpoolSegment",false);
            ShopPiece("purchasedGrindleSpoolPiece",false);
            const string flags=@"hasSilkSpecial hasNeedleThrow hasThreadSphere hasParry hasHarpoonDash hasSilkCharge
hasSilkBomb hasSilkBossNeedle hasNeedolin hasNeedolinMemoryPowerup hasDash hasBrolly
hasWalljump hasDoubleJump hasQuill hasChargeSlash hasSuperJump openedCitadelSpaLeft
openedCitadelSpaRight hasJournal HasMossGrottoMap HasWildsMap HasBoneforestMap
HasDocksMap HasGreymoorMap HasBellhartMap HasShellwoodMap HasCrawlMap
HasHuntersNestMap HasJudgeStepsMap HasDustpensMap HasSlabMap HasPeakMap
HasCitadelUnderstoreMap HasCoralMap HasSwampMap HasCloverMap HasAbyssMap HasHangMap
HasSongGateMap HasHallsMap HasWardMap HasCogMap HasLibraryMap HasCradleMap
HasArboriumMap HasAqueductMap HasWeavehomeMap HasBayTownMap HasBaySeaMap
HasBayFortMap HasBlueIslandMap HasBayGalleonMap HasBayKelpForestMap hasPinBench
hasPinCocoon hasPinShop hasPinSpa hasPinStag hasPinTube hasPinFleaMarrowlands
hasPinFleaMidlands hasPinFleaBlastedlands hasPinFleaCitadel hasPinFleaPeaklands
hasPinFleaMucklands hasMarker hasMarker_a hasMarker_b hasMarker_c hasMarker_d
hasMarker_e HasMelodyArchitect HasMelodyLibrarian HasMelodyConductor
UnlockedMelodyLift completedMemory_reaper completedMemory_wanderer
completedMemory_beast completedMemory_witch completedMemory_toolmaster
completedMemory_shaman defeatedMossMother defeatedMossEvolver skullKingShortcut
bone01shortcutPlat mosstown01_shortcut defeatedBellBeast defeatedAntQueen
defeatedAntQueenAfterRedMemory defeatedLace1 defeatedSongGolem openedTallGeyser
openedGeyserShaft openedSongGateDocks openedDocksBackEntrance docks_02_shortcut_right
docks_02_shortcut_left defeatedDockForemen PurchasedPilgrimsRestToolPouch
antMerchantShortcut defeatedBoneFlyerGiant defeatedBoneFlyerGiantGolemScene
openedBeastmasterDen openedCauldronShortcut cauldronShortcutUpdraft
defeatedAntTrapper defeatedGuardBoneEast25 defeatedVampireGnatBoss defeatedCrowCourt
defeatedWispPyreEffigy shellwoodTwigShortcut defeatedSplinterQueen
defeatedShellwoodRosaryPilgrim sethShortcut defeatedSeth defeatedFlowerQueen
openedDust05Gate UnlockedDustCage defeatedRoachkeeperChef defeatedPhantom
PurchasedBelltownToolPouch PurchasedForgeToolKit openedGateCoral_14 defeatedZapGuard1
defeatedCoralDrillers defeatedCoralBridgeGuard1 defeatedCoralBridgeGuard2
defeatedCoralKing defeatedLastJudge purchasedGrindleToolKit defeatedCoralDrillerSolo
defeatedZapCoreEnemy defeatedGreyWarrior defeatedFirstWeaver defeatedBroodMother
openedShellwoodShortcut openedUnder_05 openedUnder_19 openedUnder_01b
PurchasedArchitectToolKit song18Shortcut libraryRoofShortcut defeatedTrobbio
defeatedTormentedTrobbio defeatedCogworkDancers defeatedLaceTower opened_cog_06_door
defeatedSongChevalierBoss defeatedWhiteCloverstag defeatedCloverDancers
completedMemory_seafarer UnlockedBaySubmersible defeatedBayTownAssault
defeatedBayGull defeatedKelpPirateCrew defeatedBlueAngel hasLavaLure hasGodfinder
UnlockedExtraBlueSlot UnlockedExtraYellowSlot UnlockedFastTravel UnlockedDocksStation
UnlockedBoneforestEastStation UnlockedGreymoorStation UnlockedBelltownStation
UnlockedCoralTowerStation UnlockedCityStation UnlockedPeakStation
UnlockedShellwoodStation UnlockedShadowStation UnlockedAqueductStation
UnlockedSongTube UnlockedUnderTube UnlockedCityBellwayTube UnlockedHangTube
UnlockedEnclaveTube UnlockedArboriumTube";
            foreach(string name in flags.Split((char[])null,StringSplitOptions.RemoveEmptyEntries)){
                var field=typeof(PlayerData).GetField(name);
                if(field!=null && !field.IsStatic && field.FieldType==typeof(bool))
                    Track(name,p=>(bool)field.GetValue(p),p=>field.SetValue(p,true));
            }
            Rank("needle",5,p=>p.nailUpgrades,(p,n)=>p.nailUpgrades=n);
            Rank("pouch",6,p=>p.ToolPouchUpgrades,(p,n)=>p.ToolPouchUpgrades=n);
            Rank("kit",6,p=>p.ToolKitUpgrades,(p,n)=>p.ToolKitUpgrades=n);
            foreach(var tool in ToolItemManager.GetAllTools().Where(o=>o!=null)){
                string k=tool.name;
                Track("tool/"+k,p=>p.Tools.GetData(k).IsUnlocked,p=>{
                    var v=p.Tools.GetData(k);v.IsUnlocked=true;
                    v.AmountLeft=ToolItemManager.GetToolStorageAmount(tool);
                    p.Tools.SetData(k,v);ToolItemManager.IncrementVersion();
                });
            }
            foreach(var crest in ToolItemManager.GetAllCrests().Where(o=>o!=null)){
                string k=crest.name;
                Track("crest/"+k,p=>p.ToolEquips.GetData(k).IsUnlocked,p=>{
                    var v=p.ToolEquips.GetData(k);v.IsUnlocked=true;v.DisplayNewIndicator=true;
                    if(v.Slots==null || v.Slots.Count==0)
                        v.Slots=crest.Slots.Select(slot=>new ToolCrestsData.SlotData{IsUnlocked=!slot.IsLocked}).ToList();
                    p.ToolEquips.SetData(k,v);ToolItemManager.IncrementVersion();
                });
            }
            foreach(var relic in CollectableRelicManager.GetAllRelics().Where(o=>o!=null)){
                string k=relic.name;
                Track("relic/"+k,p=>p.Relics.GetData(k).IsCollected,p=>{
                    var v=p.Relics.GetData(k);v.IsCollected=true;p.Relics.SetData(k,v);
                });
            }
            var quests=QuestManager.GetAllQuests().Where(o=>o!=null).ToArray();
            var full=quests.OfType<FullQuestBase>().ToArray();
            var turnIns=SharedTurnIns(full);
            foreach(var quest in quests){
                string k=quest.name;
                bool shared=turnIns.Contains("quest/"+k);
                Track("quest/"+k,p=>p.QuestCompletionData.GetData(k).WasEverCompleted,p=>{
                    var v=p.QuestCompletionData.GetData(k);
                    // Native item hand-ins set the flags without adding to a target counter.
                    if(shared)v.IsAccepted=true;
                    else v.CompletedCount=Math.Max(1,v.CompletedCount);
                    v.SetCompleted();
                    p.QuestCompletionData.SetData(k,v);QuestManager.IncrementVersion();
                });
            }
            facts.Sort((a,b)=>String.CompareOrdinal(a.Name,b.Name));
            // Keep the complete v0.2.2 prefix intact, including its sort order.
            originalSize=facts.Count;
            originalSchema=facts.Aggregate(2166136261u,(hash,f)=>Hash(hash,f.Name));
            Flags(@"greatBoneGateOpened bone03_openedTrapdoor bone03_openedTrapdoorForRockRoller
explodeWallMosstown3 Bone_East_04b_ExplodeWall PilgrimsRestDoorBroken explodeWallBoneEast18c
shellwoodBellshrineTwigWall OpenedCrowSummonsDoor aspid_04_gate slab_cloak_gate_reopened
slab_05_gateOpen slab_07_gateOpen slab_17_openedGateRight slab_17_openedGateLeft
laceTowerDoorOpened cog7_gateOpened bellShrineBoneForest bellShrineWilds bellShrineGreymoor
bellShrineShellwood bellShrineBellhart bellShrineEnclave bonebottomQuestBoardFixed
SeenBoneBottomShopKeep HeardBoneBottomShopKeepPostBoss pilbyMeetConvo learnedPilbyName
pilbyCampConvo pilbyFirstRepeatConvo pilbyMosstownConvo pilbyGotSprintConvo
pilbyBellhartConvo pilbySeenAtPilgrimsRest pilbyPilgrimsRestMeetConvo shermaConvoBellBeast
shermaSeenInBellhart shermaSeenInSteps shermaConvoCoralBench shermaConvoCoralJudges
shermaCitadelEntrance_Seen shermaCitadelSpa_Seen shermaCitadelEnclave_Seen purchasedGrindleSimpleKey
PurchasedArchitectKey MerchantEnclaveWardKey MerchantEnclaveSimpleKey collectedWardKey
collectedWardBossKey PurchasedBaySimpleKey collectedFortCellKey CollectedDustCageKey
BallowGivenKey BayMansionAttendantGaveKey metSherma metShermaPilgrimsRest metShermaEnclave
metMapper metDruid metLearnedPilgrim metDicePilgrim metGarmond MetHalfwayHunterFan
MetHunterFanOutside MetCrestUpgrader MetBoneBottomShopKeep metAntQueenNPC MetPilgrimsRestShop
MetAntMerchant MetPinChallengeBug MetHalfwayBartender MetSethNPC MetWoodWitch
metGrubFarmer MetGrubFarmerMimic metSwampMuckmen MetBelltownShopkeep MetBelltownBagpipers
MetBelltownDoctorDoor MetBelltownDoctor MetFisherHomeBasic MetFisherHomeFull
MetBelltownRelicDealer MetForgeDaughter metGatePilgrim MetMaskMaker MetArchitect
MetCityMerchantScavenge MetCityMerchantEnclave MetGourmandServant metCaretaker
MetEnclaveScaredPilgrim MetCaravanTroupeLeader MetCaravanTroupeLeaderGreymoor
MetCaravanTroupeLeaderGreymoorScared MetCaravanTroupeLeaderJudge MetTroupeHunterWild
MetSeamstress MetCaravanSpider MetCaravanSpiderCoral MetBayMansionAttendant",false);
            Flags("BoneBottomShopKeepLeft BonebottomBellwayPilgrimLeft pilbyAtPilgrimsRest pilbyLeftPilgrimsRest shermaCitadelEntrance_Left shermaCitadelSpa_Left",true);
            Passage("Bone_01","Bone Lever");Passage("Bone_01","Breakable Wall");
            Passage("Bone_03","Song_lever_side");
            Passage("Bone_04","Bone Lever");Passage("Bone_04","Bone Gate");
            Passage("Bone_04","Song_lever_side");Passage("Bone_04","Song_lever_side right");
            Passage("Mosstown_01","Trapdoor Lever");
            Passage("Mosstown_02","Breakable Wall");Passage("Mosstown_02","Vine Platform");
            Passage("Mosstown_02","Thick Silk Vines");Passage("Mosstown_02","Thick Silk Vines (1)");
            Passage("Tut_03","Moss Vine Cluster");Passage("Tut_03","Moss Vine Cluster (1)");
            previousSize=facts.Count;previousSchema=WithPool();
            ShopCopy("PurchasedBonebottomToolMetal","Tool Metal");
            ShopCopy("MerchantEnclaveToolMetal","Tool Metal");
            foreach(string name in new[]{"PurchasedPilgrimsRestMemoryLocket","PurchasedBelltownMemoryLocket",
                "purchasedGrindleMemoryLocket","MerchantEnclaveSocket","PurchasedBayMemoryLocket"})
                ShopCopy(name,"Crest Socket Unlocker");
            ShopPiece("MerchantEnclaveShellFragment",true);
            ShopPiece("MerchantEnclaveSpoolPiece",false);
            Flags(@"PurchasedBonebottomFaithToken PurchasedBayTreasureTracker BelltownFurnishingDesk
BelltownFurnishingGramaphone BelltownFurnishingFairyLights BelltownFurnishingSpa
BelltownHouseUnlocked wardBossHatchOpened",false);
            foreach(var gate in KeyDoors.Persistent)Passage(gate.Key,gate.Value);
            if(facts.Count>Progress.Limit*8 || !facts.Any(f=>f.Name=="hasDash") || !facts.Any(f=>f.Name.StartsWith("tool/")))
                throw new InvalidOperationException("Unsupported reward catalog");
            Schema=WithPool();
            // Counts live in native inventory, not the sidecar. Keep the save
            // fingerprint intact and negotiate the exact live layout separately.
            Funds.SetQuestStacks(QuestStacks(full,turnIns));
            SessionSchema=Schema;
            for(int i=0;i<Funds.Items.Length;i++)
                SessionSchema=Hash(SessionSchema,Funds.Items[i]+"/"+Funds.Cap(i).ToString(System.Globalization.CultureInfo.InvariantCulture));
            Review=new byte[(facts.Count+7)/8];
            for(int i=0;i<facts.Count;i++){
                string key=facts[i].Name;
                if(key.StartsWith("story/",StringComparison.Ordinal) ||
                    (key.StartsWith("quest/",StringComparison.Ordinal) && !turnIns.Contains(key)) ||
                    key.StartsWith("HasMelody",StringComparison.Ordinal) ||
                    key.StartsWith("completedMemory_",StringComparison.Ordinal))
                    Review[i/8]|=(byte)(1<<(i%8));
            }
            Debug.Log("Threadbound catalog "+Schema+" "+string.Join(", ",facts.GroupBy(f=>f.Name.Contains("/")?f.Name.Split('/')[0]:"flags").Select(g=>g.Key+"="+g.Count())));
        }
        public byte[] Read(PlayerData p){
            var data=new byte[(facts.Count+7)/8];
            for(int i=0;i<facts.Count;i++)if(facts[i].Has(p))data[i/8]|=(byte)(1<<(i%8));
            return data;
        }
        public bool Won(byte battle,byte[] data){
            var spec=Battle.Get(battle);
            string flag=spec==null?null:spec.Win;
            if(flag==null)return false;
            int i=facts.FindIndex(f=>f.Name==flag);
            return i>=0 && (data[i/8]&(1<<(i%8)))!=0;
        }
        public int Grant(PlayerData p,byte[] data){
            var added=new List<string>();
            for(int i=0;i<facts.Count;i++){
                if((data[i/8]&(1<<(i%8)))==0 || facts[i].Has(p))continue;
                facts[i].Grant(p);added.Add(facts[i].Name);
            }
            if(added.Count>0)KeyDoors.Refresh(p);
            if(added.Count>0)Debug.Log("Threadbound learned "+String.Join(", ",added.Take(15)));
            return added.Count;
        }
    }
}
