# Coverage: SRD 5.2.1 → engine → tests

What the rules engine implements, where the rule is printed in the pinned `manuals/SRD_CC_v5.2.1.pdf`, which
code or data handles it, and which tests prove it. Tests live in `engine/tests/Dm.Core.Tests/Rules/` and are
named `File.Method`. Run them with `. tools/env.sh && dotnet test engine/Dm.sln`.

Status values: **Done** = mechanised as printed; **Done; README deviation N** = mechanised with the stated
simplification; **Partial** = some of the printed mechanics are missing (the README's Deviations section says
which); **Text only / Narrative only** = the record exists for reference and the Dungeon Master must adjudicate.
Deviation numbers refer to [`README.md`](README.md#deviations).

"—" in the page column marks engine procedures that are not a single SRD rule.

## Core resolution

| Feature | SRD page | Handler | Tests | Status |
| --- | --- | --- | --- | --- |
| Ability modifiers, proficiency bonus | 5–6, 8 | `AbilityScores.Mod`, `Stats.CheckBonus`, `tables.json` | `ChecksTests.AbilityCheck_AddsAbilityModifierAndProficiency`<br>`RulepackTests.Tables_Golden` | Done |
| Ability checks against a DC; typical DCs | 6 | `Checks.AbilityCheck`, `Checks.SkillCheck`, `Checks.ImprovisedDc` | `ChecksTests.Check_MeetsDc_Succeeds_BelowFails`<br>`ChecksTests.CheckEvents_CarryTheFullBreakdown` | Done |
| Natural 20 / natural 1 matter only on attack rolls | 7, 14 | `Checks.Resolve`, `Attacks` | `ChecksTests.Natural20_DoesNotAutoSucceedAnAbilityCheck_NorNatural1AutoFail`<br>`CombatTests.Natural20_AlwaysHits_AndDoublesTheDamageDice`<br>`CombatTests.Natural1_AlwaysMisses` | Done |
| Advantage and Disadvantage (cancel, never stack) | 7 | `D20Test`, `Rng` | `ChecksTests.AdvantageAndDisadvantage_TakeHigherLower_AndCancel` | Done |
| Saving throws, save proficiency | 7 | `Checks.SavingThrow` | `ChecksTests.SavingThrow_AddsProficiency_OnlyWhenProficient`<br>`ChecksTests.MonsterPrintedSaveAndSkillBonuses_OverrideComputedOnes` | Done |
| Heroic Inspiration (reroll) | 8 | `Checks.Resolve` (`use_inspiration`) | `ChecksTests.HeroicInspiration_RerollsAFailure_AndIsSpent`<br>`ChecksTests.HeroicInspiration_IsKept_WhenTheRollAlreadySucceeds` | Done |
| Skill and tool proficiency together give Advantage | 93, 193 | `Checks.SkillCheck` (`RollOptions.ToolId`) | `ChecksTests.ToolAndSkillProficiencyTogether_GiveAdvantage` | Done |
| Passive Perception | 186 | `Stats.PassivePerception` | `ChecksTests.PassivePerception_IsTenPlusTheCheckBonus`<br>`WorldProceduresTests.PassivePerception_VersusStealth` | Done |
| Group checks (half must succeed) | — | `Exploration.GroupCheck` | `WorldProceduresTests.GroupCheck_SucceedsWhenAtLeastHalfSucceed` | Done. Engine convention: the SRD 5.2.1 has no group-check rule; this is the Player's Handbook procedure. |
| Armor Class, armor training, Strength requirement, Stealth Disadvantage | 92 | `Stats.ArmorClassDetail`, `Checks.ArmorPenalty` | `RulepackTests.ArmorTable_Golden`<br>`ChecksTests.ArmorWithoutTraining_DisadvantageOnStrAndDexTests`<br>`ChecksTests.HeavyArmor_StealthDisadvantage_AndSpeedPenaltyBelowStrength` | Done |
| Exhaustion (−2 per level to D20 Tests, −5 ft Speed, death at 6) | 181 | `D20Test`, `Stats.Speed`, `Lifecycle.ChangeExhaustion` | `ChecksTests.Exhaustion_SubtractsTwoPerLevel_AndFiveFeetOfSpeed` | Done |
| Conditions (15), declarative | 177–191 | `conditions.json` → `ConditionRules`, `Stats.Conditions`, `Lifecycle.ApplyCondition` | `RulepackTests.Conditions_CarryTheirRules`<br>`ChecksTests.Conditions_ImposeDisadvantageOnChecks`<br>`ChecksTests.Conditions_AutoFailStrengthAndDexteritySaves`<br>`ChecksTests.Restrained_HasDisadvantageOnDexSaves`<br>`ChecksTests.BlindedCreature_AutoFailsSightChecks`<br>`CombatTests.SpeedZero_Conditions_PreventMovement_ButStunnedDoesNot`<br>`CombatTests.HitsOnAParalyzedTargetWithinFiveFeet_AreCriticals`<br>`HealthTests.PetrifiedCreature_ResistsEverything` | Done |
| Light and vision: bright/dim/dark, Darkvision, Blindsight | 11, 177, 180 | `Sight.LightAt`, `Sight.CanSee` | `SpellTests.Light_CantripLightsTheBearer`<br>`BuilderTests.ElfLineages` | Partial: see README deviation 18 |

## Damage, healing, dying

| Feature | SRD page | Handler | Tests | Status |
| --- | --- | --- | --- | --- |
| Resistance, Vulnerability, Immunity (order of application) | 17 | `Health.ApplyDamage` | `HealthTests.Resistance_Halves_Vulnerability_Doubles_Immunity_Negates`<br>`HealthTests.ResistanceAndVulnerability_OrderIsResistThenDouble`<br>`RulepackTests.Skeleton_And_Zombie_DefencesMatchTheStatBlocks` | Done |
| Temporary Hit Points | 18 | `Health.GrantTempHp`, `Health.ApplyDamage` | `HealthTests.TemporaryHitPoints_AbsorbFirst_AndDoNotStack`<br>`SpellTests.FalseLife_GrantsTemporaryHitPoints_MoreWhenUpcast` | Done |
| Dropping to 0 HP, massive damage | 17 | `Health.ApplyDamage` | `HealthTests.Monster_DiesAtZero_PlayerCharacter_FallsUnconscious`<br>`HealthTests.MassiveDamage_KillsOutright` | Done; monsters die at 0 (README deviation 6) |
| Death Saving Throws (3/3, natural 1 and 20) | 17, 181 | `Health.DeathSave`, `CombatEngine.BeginTurn` | `HealthTests.DeathSaves_ThreeSuccesses_Stabilise`<br>`HealthTests.DeathSaves_ThreeFailures_Kill`<br>`HealthTests.DeathSave_Natural1_CountsTwice_Natural20_RevivesWithOneHp`<br>`CombatTests.DyingCharacter_RollsDeathSavesAtTurnStart_AndCanBeStabilizedWithinFiveFeet` | Done |
| Damage at 0 HP is a failed death save (two on a critical hit) | 17 | `Health.ApplyDamage` | `HealthTests.DamageAtZeroHp_IsADeathSaveFailure_TwoOnACrit` | Done |
| Stabilizing (Medicine DC 10, within 5 ft by errata), Stable recovery | 17, 188 | `CombatEngine.DoStabilize`, `Health.Stabilize`, `Items.RecoverStable` | `HealthTests.Stabilize_StopsDeathSaves_AndStableCreatureRecoversLater`<br>`CombatTests.DyingCharacter_RollsDeathSavesAtTurnStart_AndCanBeStabilizedWithinFiveFeet`<br>`RulepackTests.RulesPatches_AreLoadedAndVersioned` | Done |
| Knocking a creature out (1 HP, Unconscious) | 17, 184 | `DamageOptions.KnockOut`, `CombatCommand.KnockOut` | `HealthTests.KnockOut_LeavesTheTargetAtOneHp_Unconscious`<br>`WorldProceduresTests.Ai_Capture_KnocksOutInsteadOfKilling` | Done |
| Healing, waking a dying creature | 17 | `Health.Heal` | `HealthTests.Healing_ADyingCreature_WakesIt_AndClearsDeathSaves`<br>`SpellTests.HealingWord_IsABonusAction_AndRevivesADyingAlly` | Done |
| Bloodied | 177 | `Creature.Bloodied` | `HealthTests.Bloodied_IsHalfHitPointsOrFewer` | Done |
| Falling (1d6 per 10 ft, Prone) | 182 | `Health.Fall` | `HealthTests.Falling_DealsD6PerTenFeet_AndKnocksProne` | Done |
| Concentration: one effect, save DC 10 or half damage (max 30), ends when Incapacitated | 179 | `Concentration` (in `Lifecycle.cs`) | `HealthTests.ConcentrationDc_IsTenOrHalfDamage_CappedAtThirty`<br>`HealthTests.Concentration_BreaksOnAFailedSave_AndWhenIncapacitated`<br>`HealthTests.Concentration_SaveIsStillForced_WhenTempHpAbsorbEverything`<br>`SpellTests.HoldPerson_EndsWhenConcentrationBreaks`<br>`WorldProceduresTests.AdvanceTime_ExpiresMinuteDurations` | Done |

## Combat flow

| Feature | SRD page | Handler | Tests | Status |
| --- | --- | --- | --- | --- |
| Initiative, turn order, rounds | 13, 184 | `CombatEngine.StartEncounter`, `Advance` | `CombatTests.Initiative_OrdersByTotal_ThenDexterity_ThenId`<br>`CombatTests.Rounds_Advance_AndTurnEventsAreEmitted`<br>`CombatTests.Commands_OutOfTurn_OrAfterTheEnd_AreRejected` | Done |
| Surprise = Disadvantage on Initiative only | 13, 189 | `CombatEngine.StartEncounter` | `CombatTests.Surprise_IsDisadvantageOnInitiative_Only` | Done |
| Movement, breaking up a move, difficult terrain, occupied spaces | 13–14, 185 | `CombatEngine.DoMove`, `WalkPath`, `StepCost` | `CombatTests.Move_SpendsFiveFeetPerCell_AndRejectsOverlongPaths`<br>`CombatTests.DifficultTerrain_CostsDouble_AndWallsBlock`<br>`CombatTests.CannotEndInAnOccupiedSpace_ButAlliesCanBePassed`<br>`CombatTests.EnemySpace_BlocksMovement_ExceptForHalflingNimbleness` | Done |
| Prone: crawling, standing up for half Speed | 186 | `CombatEngine.DoMove` (`option` stand/crawl) | `CombatTests.StandingUp_CostsHalfSpeed_CrawlingCostsDouble`<br>`CombatTests.ProneTarget_AdvantageWithinFiveFeet_DisadvantageFromRange` | Done |
| Opportunity Attacks; none on Disengage, teleport or forced movement | 15, 185 | `CombatEngine.WalkPath`, `Attacks.BestMeleeAttack`, `EffectExecutor.ForcedMove`/`Teleport` | `CombatTests.LeavingReach_ProvokesAnOpportunityAttack_UsingTheReaction`<br>`CombatTests.MovingWithinReach_DoesNotProvoke`<br>`CombatTests.Disengage_PreventsOpportunityAttacks`<br>`CombatTests.ForcedMovement_And_Teleportation_NeverProvoke` | Done |
| Attack rolls, critical hits (double dice) | 14–16 | `Attacks.Begin`, `Attacks.Finish` | `CombatTests.AttackRoll_HitsWhenTotalMeetsArmorClass`<br>`CombatTests.Natural20_AlwaysHits_AndDoublesTheDamageDice` | Done |
| Ranged attacks: range, long range, in melee, ammunition | 15, 89 | `Attacks.Begin`, `CombatEngine.DoAttack` | `CombatTests.RangedAttack_InMelee_HasDisadvantage_AndSpendsAmmunition`<br>`CombatTests.RangedAttack_LongRange_Disadvantage_BeyondIt_Illegal_NoAmmo_Illegal`<br>`RulepackTests.WeaponRanges_Golden` | Done |
| Cover (half +2, three-quarters +5, total) | 15, 179 | `Sight.Cover`, `IBattlefield.CoverBetween` | `CombatTests.Cover_AddsToArmorClass_AndTotalCoverBlocks` | Done; README deviation 16 |
| No flanking rule | — | (absent by design) | — | Done |
| Dash, Disengage, Dodge | 180–181 | `CombatEngine.DoStandard` | `CombatTests.Dash_AddsSpeed_Once`<br>`CombatTests.Disengage_PreventsOpportunityAttacks`<br>`CombatTests.Dodge_ImposesDisadvantage_UntilTheDodgersNextTurn` | Done |
| Help (attack; check needs proficiency) | 182 | `CombatEngine.DoHelp` | `CombatTests.Help_GivesTheNextAllyAttackAdvantage_NotTheHelper`<br>`CombatTests.HelpWithACheck_RequiresProficiencyInTheSkill` | Done |
| Hide (DC 15, needs cover or obscurement), finding hidden creatures | 183, 187 | `CombatEngine.DoStandard`, `RecheckHidden`, `DoSearchStudy` | `CombatTests.Hide_NeedsCover_ThenGrantsAdvantage_AndAttackingReveals`<br>`CombatTests.Hide_FailsBelowDc15`<br>`CombatTests.Search_FindsAHiddenEnemy_WhenPerceptionBeatsItsStealth` | Done; README deviation 15 |
| Search (Wisdom skills) and Study (Intelligence skills) | 187, 189 | `CombatEngine.DoSearchStudy` | `CombatTests.Search_FindsAHiddenEnemy_WhenPerceptionBeatsItsStealth` | Partial: README deviation 22 |
| Influence (DC 15 or Intelligence; attitude) | 184 | `Social.Influence`, `CombatEngine.DoInfluence` | `WorldProceduresTests.Influence_WillingAndUnwillingNeedNoRoll`<br>`WorldProceduresTests.Influence_DcIsFifteenOrIntelligence_AttitudeGivesAdvantageOrDisadvantage`<br>`CombatTests.Influence_InCombat_UsesTheAction` | Done; README deviation 21 |
| Utilize, equipping, Potion of Healing as a Bonus Action | 191, 236 | `CombatEngine.DoUtilize`, `DoEquip`, `Items.Use` | `CombatTests.FastHands_UsesAnItemAsABonusAction_AndPotionsAreBonusActionsForEveryone`<br>`CombatTests.Equip_SwapsWeapons_ShieldTakesTheAction`<br>`WorldProceduresTests.Items_PotionOutsideCombat_HealersKitStabilises_AmmunitionHalfRecovered` | Done; README deviations 13–14 |
| Ready | 186 | `CombatEngine.DoReady`, `ReadiedRequest` | `CombatTests.ReadiedAttack_TriggersWhenAnEnemyComesIntoReach` | Partial: attacks only (README deviation 7) |
| Unarmed Strike: damage, Grapple, Shove (target saves) | 190 | `CombatEngine.DoAttack` (`option`) | `CombatTests.UnarmedStrike_DealsOnePlusStrength`<br>`CombatTests.Grapple_IsResolvedByTheTargetsSave_AndCanBeEscaped`<br>`CombatTests.Shove_KnocksProne_OnAFailedSave_AndSizeLimitsApply`<br>`CombatTests.ForcedMovement_And_Teleportation_NeverProvoke` | Done |
| Grappled: Speed 0, dragging, escaping, ending | 182 | `Lifecycle.CheckGrapples`, `CombatEngine.DoEscape`, `WalkPath` | `CombatTests.Grapple_EndsWhenTheGrapplerIsIncapacitated_AndTargetIsDraggedAlong` | Done |
| Light property: extra attack as a Bonus Action without ability modifier | 89 | `CombatEngine.DoAttack`, `LightExtraAvailable` | `CombatTests.LightWeapons_ExtraAttack_IsABonusAction_WithoutAbilityModifier` | Done |
| One spell slot per turn; Magic action | 105, 185 | `Spellcasting.Validate`, `CombatEngine.DoMagic` | `SpellTests.OnlyOneSpellSlot_PerTurn`<br>`SpellTests.LeveledSpell_SpendsASlot_CantripDoesNot_AndNoSlotNoCast` | Done |
| Reactions: one per round, regained at own turn start; player prompts | 186 | `PendingReaction`, `CombatEngine.Execute` | `CombatTests.Shield_IsOfferedToAPlayer_AndTurnsTheHitIntoAMiss`<br>`CombatTests.Shield_Declined_TheHitLands`<br>`WorldProceduresTests.SaveAndRestore_WhileAReactionIsPending` | Done |
| Timed effects: rounds, "until the start/end of turn", repeat saves | — | `Lifecycle.TickTurn`, `SetDuration` | `CombatTests.Mastery_Slow_ReducesSpeedByTenFeet`<br>`CombatTests.Ghoul_Claw_ParalysesOnAFailedSave_AndTheSaveRepeatsAtTurnEnd`<br>`SpellTests.Sleep_IsAWisdomSave_FirstIncapacitated_ThenUnconscious_AndElvesAreImmune` | Done |
| End of combat, XP award | 23, 256 | `CombatEngine.CheckEnd`, `EndEncounter`, `Progression.EncounterXp` | `CombatTests.Victory_EndsTheEncounter_AndSplitsXp`<br>`CombatTests.Defeat_WhenThePartyIsDown_Flee_And_Surrender_EndFights`<br>`CombatTests.Reinforcements_CanJoinARunningEncounter` | Done; README deviations 19–20 |
| Legal actions listing | — | `CombatEngine.GetLegalActions` | `CombatTests.LegalActions_ListWhatTheActiveCreatureCanDo` | Done |
| Improvised actions (DM rulings) | — | `CombatEngine.DoImprovised`, `EffectExecutor.Validate` | `CombatTests.ImprovisedAction_RunsACheckThenDeclaredEffects`<br>`CombatTests.ImprovisedAction_FailedCheck_DoesNothing_AndBadEffectsAreRejected`<br>`ReadmeSnippetsTests.Snippet6_ImprovisedActions` | Done |
| Save and restore mid-combat | — | `Json`, plain-data `Creature`/`Encounter` | `WorldProceduresTests.MidCombat_SaveAndRestore_ContinuesIdentically`<br>`WorldProceduresTests.SaveAndRestore_WhileAReactionIsPending`<br>`BuilderTests.Creature_RoundTripsThroughJson` | Done |

## Weapon mastery properties

SRD pages 89–90. A mastery applies only when the wielder has chosen that weapon kind (`Mastery_RequiresHavingChosenTheWeapon`).

| Feature | SRD page | Handler | Tests | Status |
| --- | --- | --- | --- | --- |
| Cleave | 90 | `Attacks.ApplyMastery` (`weapons.json` `mastery`) | `CombatTests.Mastery_Cleave_HitsASecondAdjacentEnemy_WithoutAbilityModifier` | Done |
| Graze | 90 | `Attacks.ApplyMastery` (`weapons.json` `mastery`) | `CombatTests.Mastery_Graze_DealsAbilityModifierDamageOnAMiss` | Done |
| Nick | 90 | `CombatEngine.DoAttack`, `LightExtraAvailable` | `CombatTests.Nick_MovesTheExtraAttackIntoTheAttackAction_OncePerTurn` | Done |
| Push | 90 | `Attacks.ApplyMastery` (`weapons.json` `mastery`) | `CombatTests.Mastery_Push_MovesALargeOrSmallerTargetTenFeet` | Done |
| Sap | 90 | `Attacks.ApplyMastery` (`weapons.json` `mastery`) | `CombatTests.Mastery_Sap_GivesDisadvantageOnTheTargetsNextAttack` | Done |
| Slow | 90 | `Attacks.ApplyMastery` (`weapons.json` `mastery`) | `CombatTests.Mastery_Slow_ReducesSpeedByTenFeet` | Done |
| Topple | 90 | `Attacks.ApplyMastery` (`weapons.json` `mastery`) | `CombatTests.Mastery_Topple_ForcesAConSave_OrProne` | Done |
| Vex | 90 | `Attacks.ApplyMastery` (`weapons.json` `mastery`) | `CombatTests.Mastery_Vex_GivesAdvantageOnTheNextAttackAgainstThatTarget` | Done |

## Species traits

`species.json` + `features.json`. Species: Human, Elf (Wood Elf, High Elf, Drow), Dwarf, Halfling, Orc, Dragonborn, Gnome, Goliath, Tiefling (`SpeciesTests.EveryLineage_Builds_WithEveryClass`, `BuilderTests.ElfLineages`, `HighElf_GainsLineageSpells_AtLevelsThreeAndFive`, `Orc_HasAdrenalineRushAndRelentlessEndurance`).

| Feature | SRD page | Handler | Tests | Status |
| --- | --- | --- | --- | --- |
| Darkvision (60 ft) (Elf) | 84 | data `modifiers` | `BuilderTests.ElfLineages` | Done |
| Darkvision (120 ft) (Dwarf, Orc) | 84 | data `modifiers` | `BuilderTests.ElfLineages` | Done |
| Dwarven Resilience (Dwarf) | 84 | data `modifiers` | `ChecksTests.DwarvenResilience_And_Brave_GiveAdvantageOnTheirSaves` | Done |
| Dwarven Toughness (Dwarf) | 84 | data `modifiers` | `BuilderTests.LevelFive_HitPointsUseTheFixedValue` | Done |
| Stonecunning (Dwarf) | 84 | data `resource` | — | Text only (uses tracked); README deviation 26 |
| Fey Ancestry (Elf) | 84 | data `modifiers` | `BuilderTests.ElfLineages` | Done |
| Keen Senses (Elf) | 84 | data `grants`, `CharacterBuilder` (skill choice) | `BuilderTests.ElfLineages` | Done |
| Trance (Elf) | 84 | `EffectExecutor` (sleep immunity) | `SpellTests.Sleep_IsAWisdomSave_FirstIncapacitated_ThenUnconscious_AndElvesAreImmune` | Partial: README deviation 26 |
| Brave (Halfling) | 86 | data `modifiers` | `ChecksTests.DwarvenResilience_And_Brave_GiveAdvantageOnTheirSaves` | Done |
| Halfling Nimbleness (Halfling) | 86 | `CombatEngine.CanEnter` | `CombatTests.EnemySpace_BlocksMovement_ExceptForHalflingNimbleness` | Done |
| Luck (Halfling) | 86 | `Checks.Resolve` | `ChecksTests.HalflingLuck_RerollsANaturalOne` | Done |
| Naturally Stealthy (Halfling) | 86 | `CombatEngine.CanStayHidden` | `BuilderTests.Quick_HalflingRogue_IsALegalLevelOneCharacter` | Done |
| Resourceful (Human) | 86 | data `grants` | `WorldProceduresTests.LongRest_RestoresEverything_AllHitDice_AndReducesExhaustion` | Done |
| Skillful (Human) | 86 | data `grants`, `CharacterBuilder` (skill choice) | `BuilderTests.Fighter_LevelOne_Golden` | Done |
| Versatile (Human) | 86 | data `grants`, `CharacterBuilder` (feat choice) | `BuilderTests.Fighter_LevelOne_Golden` | Done |
| Adrenaline Rush (Orc) | 86 | data `resource`, `CombatEngine.DoFeature` | `BuilderTests.Orc_HasAdrenalineRushAndRelentlessEndurance` | Done |
| Relentless Endurance (Orc) | 86 | data `resource`, `Health.ApplyDamage` | `HealthTests.RelentlessEndurance_DropsToOneHp_OncePerLongRest`<br>`BuilderTests.Orc_HasAdrenalineRushAndRelentlessEndurance` | Done |
| Breath Weapon, Damage Resistance (Dragonborn) | 84 | `breath` handler in `CombatEngine.DoFeature`, lineage `modifiers` | `SpeciesTests.Dragonborn_BreatheOnAllInTheCone_AndResistTheirOwnKind` | Partial: README deviation 50 |
| Gnomish Cunning (Gnome) | 85 | data `modifiers` | `SpeciesTests.Gnomes_AreSmall_AndHardToFool` | Done |
| Giant Ancestry (Goliath) | 85 | `Attacks.GiantBoon`, `Attacks.Rebuke`, `Attacks.Answer` | `SpeciesTests.AGoliathsBlow_CarriesTheGiantsBoon_OncePerTurn`<br>`SpeciesTests.AGoliathAnswersABlow`<br>`SpeciesTests.TheCloudGiantsKin_StepsThroughTheAir_ForAUseOfTheirAncestry` | Partial: README deviation 50 |
| Large Form, Powerful Build (Goliath) | 85 | data `actions`, `CombatEngine` (escape) | — | Partial: README deviation 50; no test of its own |
| Fiendish Legacy, Otherworldly Presence (Tiefling) | 86 | lineage data, `grants` | `SpeciesTests.ATieflingsOwnCantrips_DoNotTakeTheClerics` | Done |

## Class features, levels 1–5

`classes.json` + `features.json`. Golden level-1 and level-5 characters: `BuilderTests.Fighter_LevelOne_Golden`, `Cleric_LevelOne_Golden`, `Wizard_LevelOne_Golden`, `Quick_HalflingRogue_IsALegalLevelOneCharacter`, `Fighter_LevelFive_Features`, `Rogue_LevelFive_Features`, `Cleric_LevelFive_SlotsSpellsAndDomain`, `Wizard_LevelFive_SpellbookAndEvoker`.

| Feature | SRD page | Handler | Tests | Status |
| --- | --- | --- | --- | --- |
| Fighting Style (Fighter 1) | 47 | data `grants`, `CharacterBuilder` (feat choice) | `BuilderTests.Fighter_LevelOne_Golden`<br>`CombatTests.Archery_AddsTwoToRangedAttacks_Defense_AddsOneToArmoredAc` | Done |
| Second Wind (Fighter 1) | 47 | data `resource`, `CombatEngine.DoFeature` | `CombatTests.SecondWind_HealsD10PlusLevel_AsABonusAction`<br>`WorldProceduresTests.ShortRest_SpendsHitDice_AndRestoresShortRestResources` | Done |
| Weapon Mastery (Fighter 1, Rogue 1) | 47 | `CharacterBuilder`, `Stats.HasMastery` | `CombatTests.Mastery_RequiresHavingChosenTheWeapon`<br>`BuilderTests.Fighter_LevelOne_Golden` | Done |
| Action Surge (Fighter 2) | 48 | data `resource`, `CombatEngine.DoFeature`, `CostProblem` | `CombatTests.ExtraAttack_TwoAttacksPerAction_ActionSurge_TwoMore`<br>`CombatTests.ActionSurge_CannotGrantASecondMagicAction` | Done |
| Tactical Mind (Fighter 2) | 48 | `Checks.Resolve` (`use_tactical_mind`) | `ChecksTests.TacticalMind_SpendsSecondWindOnlyWhenItTurnsFailureIntoSuccess` | Done |
| Improved Critical (Champion 3) | 49 | data `modifiers` | `CombatTests.ImprovedCritical_CritsOnNineteen` | Done |
| Remarkable Athlete (Champion 3) | 49 | data `modifiers` | `ChecksTests.RemarkableAthlete_And_Alert_AffectInitiative` | Partial: README deviation 26 |
| Ability Score Improvement (Fighter 4, Rogue 4, Cleric 4, Wizard 4) | 87 | `Progression.LevelUp` | `BuilderTests.LevelUp_OneStepAtATime_WithChoices`<br>`BuilderTests.LevelUp_ConstitutionIncrease_IsRetroactive`<br>`BuilderTests.LevelUp_FeatInsteadOfAsi_AndIllegalChoices` | Done |
| Extra Attack (Fighter 5) | 48 | data `grants` | `CombatTests.ExtraAttack_TwoAttacksPerAction_ActionSurge_TwoMore` | Done |
| Tactical Shift (Fighter 5) | 48 | `CombatEngine.DoFeature` | `CombatTests.TacticalShift_SecondWindGrantsHalfSpeedMovementWithoutOpportunityAttacks` | Done, simplified: README deviation 9 |
| Expertise (Rogue 1) | 61 | data `grants`, `CharacterBuilder.ChooseExpertise` | `BuilderTests.Quick_HalflingRogue_IsALegalLevelOneCharacter` | Done |
| Sneak Attack (Rogue 1) | 61 | `Attacks` (damage riders) | `CombatTests.SneakAttack_NeedsAdvantageOrAnAdjacentAlly_AndFinesseOrRanged`<br>`CombatTests.SneakAttack_OncePerTurn_ButAgainOnAnOpportunityAttack` | Done |
| Rage, Unarmored Defense (Barbarian 1) | 28 | `Rage` (Lifecycle.cs), data `modifiers` | `MartialClassTests.Rage_ResistsWeapons_HitsHarder_AndEndsWhenNotKeptUp`<br>`MartialClassTests.Rage_IsRefusedInHeavyArmor_AndStopsSpells` | Done; README deviation 32 |
| Danger Sense, Reckless Attack, Primal Knowledge, Fast Movement, Frenzy (Barbarian 2–5) | 28–30 | `Stats.Modifiers`, `Attacks`, `Rage.CheckAbility` | `MartialClassTests.RecklessAttack_IsDeclaredBeforeTheFirstAttack_AndCutsBothWays`<br>`MartialClassTests.Frenzy_AddsDiceOnce_WhenRecklessAndRaging` | Done |
| Favored Enemy, Hunter's Mark, Ensnaring Strike, Colossus Slayer (Ranger) | 57–61 | `Spellcasting.QuarryFell`, `Spellcasting.AfterHitTarget`, `Attacks` | `MartialClassTests.HuntersMark_AddsForceDamage_AndMovesForFree_WhenTheQuarryFalls`<br>`MartialClassTests.EnsnaringStrike_NeedsAHit_ThenRestrains_AndBitesEachTurn` | Done; README deviations 33–35 |
| Lay On Hands, Divine Smite, Searing Smite, Sacred Weapon, Divine Sense (Paladin) | 53–57 | `CombatEngine.LayOnHands`, `Spellcasting.AfterHitTarget`, `Lifecycle.TickTurn` | `MartialClassTests.LayOnHands_HealsFromThePool_AndCuresPoison`<br>`MartialClassTests.DivineSmite_OnlyAfterAMeleeHit_AndBurnsUndeadMore`<br>`MartialClassTests.SearingSmite_KeepsBurning_UntilTheSave` | Done; README deviations 33, 36 |
| Wild Shape, Wild Resurgence, Primal Order (Druid 1–5) | 42–43 | `WildShape`, `Creature.Form`, `CombatEngine.DoFeature` | `DruidTests.TheWolf_HasTheWolfsBody_AndTheDruidsMind_AndGivesItAllBack`<br>`DruidTests.FallingDown_Dying_AndTime_EndTheShape`<br>`DruidTests.Resurgence_TurnsSlotsIntoShapes_AndOneShapeIntoASlot` | Done; README deviation 52 |
| Circle of the Land Spells, Land's Aid (Druid 3) | 45–46 | `classes.json`, `features.json` | `DruidTests.ADruid_IsBuilt_WithItsLandAndItsShapes`<br>`DruidTests.LandsAid_DrainsFoes_AndHealsAFriend` | Done; README deviation 52 |
| Bardic Inspiration, Font of Inspiration (Bard 1, 5) | 31–33 | `Inspiration`, `Checks.Resolve`, `CombatEngine.DoFeature` | `BardTests.Inspiration_TurnsAFailureAround_AndIsSpentOnlyThen`<br>`BardTests.FontOfInspiration_TradesASlotForADie` | Done; README deviation 42 |
| Jack of All Trades, Expertise, Bonus Proficiencies, Cutting Words (Bard 2–3) | 33–35 | `Stats.CheckBonus`, `Attacks.Mocker` | `BardTests.JackOfAllTrades_HelpsOnlyUntrainedSkills`<br>`BardTests.CuttingWords_CanTurnAHitOnAFriendIntoAMiss`<br>`BardTests.CuttingWords_IsAskedOfAPlayer` | Partial: README deviation 42 |
| Vicious Mockery, Dissonant Whispers, Hideous Laughter, Bane, Heroism, Invisibility, Hypnotic Pattern, Charm Person | 112–171 | data `effects`; `Health`, `Lifecycle.TickTurn` | `BardTests.ViciousMockery_SpoilsTheNextAttack`<br>`BardTests.HideousLaughter_FellsThem_AndPainMayWakeThem`<br>`BardTests.Bane_SubtractsADie`<br>`BardTests.Heroism_GivesFreshHeartEveryTurn` | Done; README deviation 44 |
| Innate Sorcery, Font of Magic, Metamagic, Sorcerous Restoration (Sorcerer 1–5) | 65–66 | `Metamagic`, `CombatEngine.DoMagic`, `Stats.SpellSaveDc` | `SorcererTests.InnateSorcery_RaisesTheDc_AndGivesAdvantage`<br>`SorcererTests.QuickenedSpell_TakesTheBonusAction_AndThenOnlyCantrips`<br>`SorcererTests.FontOfMagic_TurnsSlotsAndPointsIntoEachOther` | Partial: README deviation 46 |
| Draconic Resilience, Draconic Spells (Sorcerer 3) | 69 | data `modifiers`, `always_prepared` | `SorcererTests.EveryLevelToFive_Builds_ForEverySpecies` | Partial: README deviation 46 |
| Martial Arts, Unarmored Defense, Unarmored Movement (Monk 1–2) | 49 | `MartialArts`, `Attacks.BuildProfile`, data `modifiers` | `MonkTests.LevelOne_IsArmoredByWits_AndLevelFive_IsFast`<br>`MonkTests.AShield_OrArmor_SpoilsTheArt`<br>`MonkTests.BareHands_StrikeWithDexterity_AndAgainAsABonusAction` | Done |
| Monk's Focus, Uncanny Metabolism (Monk 2) | 49 | `CombatEngine.DoFeature`, `MartialArts.Metabolism` | `MonkTests.AFlurrysSecondBlow_FindsAnotherEnemy_WhenTheFirstFalls`<br>`MonkTests.PatientDefense_AndStepOfTheWind`<br>`MonkTests.ASpentMonk_DrawsBreath_WhenAFightBegins_OncePerDay` | Partial: README deviation 51 |
| Deflect Attacks, Slow Fall, Stunning Strike (Monk 3–5) | 50 | `MartialArts`, `Health.Fall` | `MonkTests.ABlow_IsTurnedAside_AndThrownBack`<br>`MonkTests.AMonk_FallsSoftly`<br>`MonkTests.AStunningStrike_FollowsAHit_OncePerTurn` | Partial: README deviation 51 |
| Open Hand Technique (Monk 3) | 51 | `MartialArts.OpenHand` | `MonkTests.AFlurry_IsTwoBlows_ForAPoint_AndTheOpenHandTopples`<br>`MonkTests.TheOpenHand_PushesAndAddles` | Partial: README deviation 51 |
| Sorcerous Burst, Chromatic Orb, Web, Fear, Blur, Grease | 114–174 | `EffectExecutor.TypeFor`, `EffectExecutor.Leap` | `SorcererTests.SorcerousBurst_PicksATypeThatHurts_AndEightsRollOn`<br>`SorcererTests.ChromaticOrb_LeapsOnce_WhenDiceMatch` | Partial: README deviation 47 |
| Pact Magic, Magical Cunning, Eldritch Invocations (Warlock 1–5) | 70–74 | `SpellcastingProgression.Pact`, `CharacterBuilder.Gain`, `Attacks.WeaponAbility` | `WarlockTests.PactSlots_ComeBackOnAShortRest_AndHalfThroughMagicalCunning`<br>`WarlockTests.AnInvocation_IsNotTakenTwice_AndThirstingBladeNeedsTheBlade` | Partial: README deviation 48 |
| Dark One's Blessing, Fiend Spells (Warlock 3) | 75 | `Health.ApplyDamage` | `WarlockTests.DarkOnesBlessing_ArmorOfShadows_AndVigor` | Complete |
| Eldritch Blast, Hex, Hellish Rebuke, Vampiric Touch, Ray of Enfeeblement | 127–171 | `Spellcasting.MaxTargets`, `Attacks.Rebuke` | `WarlockTests.EldritchBlast_HasTwoBeamsAtFive_ThatHurtAndPush`<br>`WarlockTests.HellishRebuke_AnswersTheBlow_IfThePlayerWants`<br>`WarlockTests.Hex_AddsToEveryHit_AndMovesOnWhenTheTargetFalls` | Partial: README deviation 49 |
| Thieves' Cant (Rogue 1) | 61 | data `grants` | `BuilderTests.Quick_HalflingRogue_IsALegalLevelOneCharacter` | Done (language granted) |
| Cunning Action (Rogue 2) | 62 | data `grants` | `CombatTests.CunningAction_DashAsBonus_OnlyForThoseWhoHaveIt`<br>`CombatTests.Hide_NeedsCover_ThenGrantsAdvantage_AndAttackingReveals` | Done |
| Steady Aim (Rogue 3) | 62 | `CombatEngine.DoFeature` | `CombatTests.SteadyAim_GivesAdvantage_AndLocksSpeed` | Done |
| Fast Hands (Thief 3) | 63 | `CombatEngine.DoUtilize` | `CombatTests.FastHands_UsesAnItemAsABonusAction_AndPotionsAreBonusActionsForEveryone` | Done |
| Second-Story Work (Thief 3) | 63 | — | — | Text only; README deviation 26 |
| Cunning Strike (Rogue 5) | 62 | `Attacks` (`cunning_strike`) | `CombatTests.CunningStrike_Trip_CostsOneSneakDie_AndKnocksProne` | Done (Poison, Trip, Withdraw); README deviations 9–10 |
| Uncanny Dodge (Rogue 5) | 62 | `Attacks` (reaction) | `CombatTests.UncannyDodge_HalvesTheDamageOfAHit` | Done |
| Spellcasting (Cleric 1) | 36 | `CharacterBuilder.UpdateSpellcasting`, `Spellcasting` | `BuilderTests.Cleric_LevelOne_Golden`<br>`BuilderTests.Cleric_LevelFive_SlotsSpellsAndDomain` | Done |
| Divine Order (Cleric 1) | 37 | `CharacterBuilder` (option) | `BuilderTests.Cleric_LevelOne_Golden` | Done |
| Protector | 37 | data `grants` | `BuilderTests.Cleric_LevelOne_Golden` | Done |
| Thaumaturge | 37 | data `modifiers` | `ChecksTests.Thaumaturge_AddsWisdomToArcanaAndReligion` | Done |
| Channel Divinity (Cleric 2) | 37 | data `resource`, `CombatEngine.DoFeature` (`divine_spark`, `turn_undead`) | `SpellTests.DivineSpark_HealsOrHarms_ForD8PlusWisdom`<br>`SpellTests.TurnUndead_FrightensAndIncapacitatesUndead_SearUndeadBurnsThem_DamageEndsIt`<br>`WorldProceduresTests.ShortRest_ClericRegainsOneChannelDivinity_WizardUsesArcaneRecovery` | Done |
| Disciple of Life (Life Domain 3) | 40 | `EffectExecutor` (heal) | `SpellTests.CureWounds_Heals2d8PlusModifier_AndDiscipleOfLifeAddsTwoPlusSlotLevel` | Done |
| Life Domain Spells (Life Domain 3) | 40 | `classes.json` `always_prepared` | `BuilderTests.Cleric_LevelFive_SlotsSpellsAndDomain` | Done |
| Preserve Life (Life Domain 3) | 40 | `CombatEngine.DoFeature` | `SpellTests.PreserveLife_SharesFiveTimesLevel_AmongTheBloodied_UpToHalfTheirMaximum` | Done |
| Sear Undead (Cleric 5) | 38 | `CombatEngine.DoFeature` | `SpellTests.TurnUndead_FrightensAndIncapacitatesUndead_SearUndeadBurnsThem_DamageEndsIt` | Done |
| Spellcasting (Wizard 1) | 77 | `CharacterBuilder.UpdateSpellcasting`, `Spellcasting` | `BuilderTests.Wizard_LevelOne_Golden`<br>`BuilderTests.Wizard_LevelFive_SpellbookAndEvoker` | Done |
| Ritual Adept (Wizard 1) | 78 | `Spellcasting.Validate` | `SpellTests.Ritual_CastsWithoutASlot_OutsideCombatOnly` | Done |
| Arcane Recovery (Wizard 1) | 78 | data `resource`, `Resting.ArcaneRecovery` | `SpellTests.ArcaneRecovery_RestoresSlotsUpToHalfLevel_OncePerLongRest`<br>`WorldProceduresTests.ShortRest_ClericRegainsOneChannelDivinity_WizardUsesArcaneRecovery` | Done |
| Scholar (Wizard 2) | 78 | `CharacterBuilder` (expertise choice) | `BuilderTests.Wizard_LevelOne_Golden` | Done |
| Evocation Savant (Evoker 3) | 81 | — | `BuilderTests.Wizard_LevelFive_SpellbookAndEvoker` | Text only; README deviation 26 |
| Potent Cantrip (Evoker 3) | 81 | `Attacks`, `EffectExecutor` | `SpellTests.PotentCantrip_HalfDamageOnAMissOrSave` | Done |
| Memorize Spell (Wizard 5) | 78 | `Resting.ShortRest` | `BuilderTests.Wizard_LevelFive_SpellbookAndEvoker` | Done |

## Feats

`feats.json`.

| Feature | SRD page | Handler | Tests | Status |
| --- | --- | --- | --- | --- |
| Alert | 87 | data `modifiers` | `ChecksTests.RemarkableAthlete_And_Alert_AffectInitiative` | Partial: README deviation 26 |
| Magic Initiate | 87 | data `resource`, `CharacterBuilder.MagicInitiate` | `BuilderTests.MagicInitiate_ExplicitChoices`<br>`SpellTests.MagicInitiateSpell_HasOneFreeCasting_ThenUsesSlots` | Done; README deviation 11 |
| Savage Attacker | 87 | `Attacks` (damage) | `CombatTests.SavageAttacker_RollsWeaponDiceTwice_OncePerTurn` | Done |
| Skilled | 87 | data `grants`, `CharacterBuilder` (skill choice) | `BuilderTests.ExplicitChoices_AreHonoured` | Done |
| Archery | 88 | data `modifiers` | `CombatTests.Archery_AddsTwoToRangedAttacks_Defense_AddsOneToArmoredAc` | Done |
| Defense | 88 | data `modifiers` | `CombatTests.Archery_AddsTwoToRangedAttacks_Defense_AddsOneToArmoredAc` | Done |
| Great Weapon Fighting | 88 | `Attacks` (damage dice) | `CombatTests.GreatWeaponFighting_TreatsOnesAndTwosAsThrees` | Done |
| Two-Weapon Fighting | 88 | `Attacks` (Light extra attack) | `CombatTests.TwoWeaponFightingStyle_AddsTheModifierToTheExtraAttack` | Done |

## Character creation and progression

| Feature | SRD page | Handler | Tests | Status |
| --- | --- | --- | --- | --- |
| Ability scores: standard array, point cost, background increases | 21 | `CharacterBuilder.Build` | `BuilderTests.PointBuy_IsAccepted_AndOverspendingIsNot`<br>`BuilderTests.IllegalBuilds_AreRejectedWithReasons`<br>`BuilderTests.ExplicitChoices_AreHonoured` | Done |
| Backgrounds (Acolyte, Criminal, Sage, Soldier): feat, skills, tool, equipment | 83 | `backgrounds.json`, `CharacterBuilder` | `BuilderTests.Fighter_LevelOne_Golden`<br>`BuilderTests.Cleric_LevelOne_Golden`<br>`BuilderTests.Wizard_LevelOne_Golden` | Done |
| Starting equipment packages, auto-equip | — | `CharacterBuilder`, `Equipment.AutoEquip` | `BuilderTests.Fighter_LevelOne_Golden`<br>`BuilderTests.Quick_HalflingRogue_IsALegalLevelOneCharacter` | Done |
| Hit points per level (fixed value), retroactive Constitution | 23 | `Progression.FixedHpPerLevel`, `Stats.MaxHp` | `BuilderTests.LevelFive_HitPointsUseTheFixedValue`<br>`BuilderTests.LevelUp_ConstitutionIncrease_IsRetroactive` | Done |
| XP thresholds, level up, subclass at 3, ASI or feat at 4 | 23 | `Progression.LevelUp`, `tables.json` | `BuilderTests.LevelUp_OneStepAtATime_WithChoices`<br>`BuilderTests.LevelUp_FeatInsteadOfAsi_AndIllegalChoices`<br>`RulepackTests.Tables_Golden`<br>`ReadmeSnippetsTests.Snippet2_BuildCharactersAndMonsters` | Done |
| Spell slots, cantrips known, prepared spells, spellbook | 37, 77 | `classes.json` `spellcasting`, `CharacterBuilder.UpdateSpellcasting` | `BuilderTests.Cleric_LevelFive_SlotsSpellsAndDomain`<br>`BuilderTests.Wizard_LevelFive_SpellbookAndEvoker`<br>`BuilderTests.HighElf_GainsLineageSpells_AtLevelsThreeAndFive` | Done; README deviation 2 |
| Determinism and serialisation of built characters | — | — | `BuilderTests.Builder_IsDeterministic`<br>`BuilderTests.Creature_RoundTripsThroughJson` | Done |

## Rests, exploration, social

| Feature | SRD page | Handler | Tests | Status |
| --- | --- | --- | --- | --- |
| Short Rest: Hit Dice, short-rest resources | 187 | `Resting.ShortRest`, `SpendHitDice` | `WorldProceduresTests.ShortRest_SpendsHitDice_AndRestoresShortRestResources`<br>`WorldProceduresTests.ShortRest_ClericRegainsOneChannelDivinity_WizardUsesArcaneRecovery`<br>`WorldProceduresTests.Resting_IsRefusedDuringCombat` | Done |
| Long Rest: all HP, all Hit Dice, slots, −1 Exhaustion; needs 1 HP; 16 hours between | 185 | `Resting.LongRest`, `CannotRest` | `WorldProceduresTests.LongRest_RestoresEverything_AllHitDice_AndReducesExhaustion`<br>`WorldProceduresTests.LongRest_NeedsOneHitPoint_AndSixteenHoursBetweenRests`<br>`WorldProceduresTests.LongRest_EndsTimedEffects_AndAllowsRepreparingSpells` | Done |
| Interrupted rests | 185, 187 | caller does not call the rest function | — | By contract (documented in `Resting`) |
| Travel pace | 192 | `Exploration.Travel`, `TravelMinutes`, `tables.json` | `WorldProceduresTests.TravelPace_Golden` | Partial: README deviation 25 |
| Stealth against passive Perception | 183, 186 | `Exploration.Sneak`, `Noticers`, `SneakPast` | `WorldProceduresTests.PassivePerception_VersusStealth` | Done |
| World clock and minute/hour durations | — | `Lifecycle.AdvanceTime` | `WorldProceduresTests.AdvanceTime_ExpiresMinuteDurations` | Done |
| Ammunition recovery (half) | 89 | `Items.RecoverAmmunition` | `WorldProceduresTests.Items_PotionOutsideCombat_HealersKitStabilises_AmmunitionHalfRecovered` | Done |

## Tactical AI

| Feature | SRD page | Handler | Tests | Status |
| --- | --- | --- | --- | --- |
| Aggressive default | — | `TacticalAi` | `WorldProceduresTests.Ai_Aggressive_ClosesAndAttacks` | Done |
| `flee_when_bloodied` | — | `TacticalAi` | `WorldProceduresTests.Ai_FleeWhenBloodied_RunsInsteadOfFighting` | Done |
| `Tactics.FleeBelowHpPct` | — | `TacticalAi` | `WorldProceduresTests.Ai_FleeBelowHpPct_LeavesTheFightAtTheMapEdge` | Done |
| `capture` | — | `TacticalAi` | `WorldProceduresTests.Ai_Capture_KnocksOutInsteadOfKilling` | Done |
| `defensive` | — | `TacticalAi` | `WorldProceduresTests.Ai_Defensive_HoldsPosition_AndDodgesWhenNothingIsInReach` | Done |
| `protect:<id>` | — | `TacticalAi` | `WorldProceduresTests.Ai_Protect_ReturnsToItsWard` | Done |
| Heals a dying ally first | — | `TacticalAi` | `WorldProceduresTests.Ai_HealsADyingAlly_BeforeAttacking` | Done |
| Area spells on clusters | — | `TacticalAi` | `WorldProceduresTests.Ai_WizardPrefersFireball_WhenEnemiesCluster` | Done |
| Pure and deterministic | — | `TacticalAi` | `WorldProceduresTests.Ai_Decide_IsDeterministic_AndNeverRollsDice` | Done |
| Pathfinding | — | `Pathfinder` | `WorldProceduresTests.Pathfinder_RoutesAroundWalls` | Done |
| Whole-fight simulations (4 PCs vs goblins ×100 seeds, mixed encounters, every monster template) | — | `TacticalAi.TakeTurn` | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors`<br>`SimulationTests.HundredSeeds_FourPcsVersusGoblins_AllFinishCleanly`<br>`SimulationTests.MixedEncounters_TwentySeedsEach_FinishCleanly`<br>`SimulationTests.SameSeed_SameFight_EventForEvent` | Done |

## Spells

`spells.json`. Every spell is also cast once by `SpellTests.EverySeedSpell_CanBeCast_WithoutErrors`; golden text facts are in `RulepackTests.Spells_Reflect2024Text`. "Data" means the spell is purely declarative effects run by `EffectExecutor`.

| Feature | SRD page | Handler | Tests | Status |
| --- | --- | --- | --- | --- |
| Acid Splash (level 0) | 107 | data effects | `SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done |
| Chill Touch (level 0) | 115 | data effects | `SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Partial: damage only (README deviation 28) |
| Fire Bolt (level 0) | 132 | data effects | `SpellTests.FireBolt_IsASpellAttack_UsingTheSpellcastingAbility`<br>`SpellTests.PotentCantrip_HalfDamageOnAMissOrSave`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done |
| Guidance (level 0) | 138 | data effects | `ChecksTests.Guidance_AddsD4ToAChosenSkill_AndBlessToSaves`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done (README deviation 28) |
| Light (level 0) | 144 | data effects | `SpellTests.Light_CantripLightsTheBearer`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Partial: creatures only (README deviation 28) |
| Mage Hand (level 0) | 145 | — | `SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Narrative only (README deviation 27) |
| Mending (level 0) | 148 | — | `SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Narrative only (README deviation 27) |
| Poison Spray (level 0) | 153 | data effects | `SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done |
| Prestidigitation (level 0) | 154 | — | `SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Narrative only (README deviation 27) |
| Ray of Frost (level 0) | 157 | data effects | `SpellTests.RayOfFrost_SlowsTheTarget`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done |
| Sacred Flame (level 0) | 159 | data effects | `SpellTests.SacredFlame_IgnoresCover_AndScalesAtLevelFive`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done |
| Shocking Grasp (level 0) | 162 | data effects | `SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Partial: damage only (README deviation 28) |
| Spare the Dying (level 0) | 163 | `Spellcasting` handler `spare_the_dying` | `SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done |
| Thaumaturgy (level 0) | 169 | — | `SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Narrative only (README deviation 27) |
| Bless (level 1) | 113 | data effects | `SpellTests.Bless_AddsD4ToAttacksAndSaves_ForUpToThree`<br>`ChecksTests.Guidance_AddsD4ToAChosenSkill_AndBlessToSaves`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done (README deviation 28) |
| Burning Hands (level 1) | 114 | data effects | `SpellTests.BurningHands_Cone_DoesNotHitTheCaster_AndUpcastAddsDice`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done |
| Cure Wounds (level 1) | 121 | data effects | `SpellTests.CureWounds_Heals2d8PlusModifier_AndDiscipleOfLifeAddsTwoPlusSlotLevel`<br>`SpellTests.HealingSpells_CannotTargetEnemies`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done |
| Detect Magic (level 1) | 123 | — | `SpellTests.Ritual_CastsWithoutASlot_OutsideCombatOnly`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Narrative only (README deviation 27) |
| Faerie Fire (level 1) | 129 | data effects | `SpellTests.FaerieFire_OutlinesTargets_GivingAdvantageAgainstThem`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done for creatures (README deviation 28) |
| False Life (level 1) | 129 | data effects | `SpellTests.FalseLife_GrantsTemporaryHitPoints_MoreWhenUpcast`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done |
| Guiding Bolt (level 1) | 138 | data effects | `SpellTests.GuidingBolt_GrantsAdvantageOnTheNextAttack`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done |
| Healing Word (level 1) | 139 | data effects | `SpellTests.HealingWord_IsABonusAction_AndRevivesADyingAlly`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done |
| Inflict Wounds (level 1) | 143 | data effects | `SpellTests.LesserRestoration_EndsAConditon_InflictWounds_AndPoisonSpray_Damage`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done |
| Mage Armor (level 1) | 145 | data effects | `SpellTests.ShieldOfFaith_AddsTwoAc_MageArmor_SetsBaseThirteen`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done |
| Magic Missile (level 1) | 146 | data effects | `SpellTests.MagicMissile_ThreeDarts_AutoHit_OneMorePerSlotLevel`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done |
| Shield (level 1) | 161 | data effects + `Attacks` (reaction on hit) | `CombatTests.Shield_IsOfferedToAPlayer_AndTurnsTheHitIntoAMiss`<br>`CombatTests.Shield_Declined_TheHitLands`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done; offered when it stops the hit (README deviation 8) |
| Shield of Faith (level 1) | 162 | data effects | `SpellTests.ShieldOfFaith_AddsTwoAc_MageArmor_SetsBaseThirteen`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done |
| Sleep (level 1) | 163 | data effects | `SpellTests.Sleep_IsAWisdomSave_FirstIncapacitated_ThenUnconscious_AndElvesAreImmune`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done; shaking awake not modelled (README deviation 28) |
| Thunderwave (level 1) | 169 | data effects | `SpellTests.Thunderwave_PushesOnAFailedSave`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done |
| Aid (level 2) | 107 | data effects | `SpellTests.Aid_RaisesMaximumAndCurrentHitPoints`<br>`WorldProceduresTests.LongRest_EndsTimedEffects_AndAllowsRepreparingSpells`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done |
| Hold Person (level 2) | 141 | data effects | `SpellTests.HoldPerson_ParalysesHumanoids_ButNotFeyGoblins`<br>`SpellTests.HoldPerson_EndsWhenConcentrationBreaks`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done |
| Lesser Restoration (level 2) | 144 | data effects | `SpellTests.LesserRestoration_EndsAConditon_InflictWounds_AndPoisonSpray_Damage`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done |
| Misty Step (level 2) | 150 | data effects | `SpellTests.MistyStep_TeleportsThirtyFeet_AsABonusAction`<br>`CombatTests.ForcedMovement_And_Teleportation_NeverProvoke`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done |
| Scorching Ray (level 2) | 159 | data effects | `SpellTests.ScorchingRay_ThreeSeparateAttackRolls`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done |
| Shatter (level 2) | 161 | data effects | `SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Partial (README deviation 28) |
| Spiritual Weapon (level 2) | 165 | data `summon` + `Summons`, `CombatEngine.DoSummonAttack` | `SpellTests.SpiritualWeapon_NeedsConcentration_AttacksOnCast_AndAsABonusActionLater`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done; moves automatically (README deviation 28) |
| Fireball (level 3) | 131 | data effects | `SpellTests.Fireball_HalfDamageOnASave_HitsEveryoneInTheSphere`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done |
| Lightning Bolt (level 3) | 144 | data effects | `SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done |
| Mass Healing Word (level 3) | 148 | data effects | `SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done |
| Revivify (level 3) | 159 | data effects | `SpellTests.Revivify_ReturnsTheRecentlyDead_ConsumingTheDiamond`<br>`SpellTests.EverySeedSpell_CanBeCast_WithoutErrors` | Done; diamond paid in coin (README deviation 12) |

## Monsters

`monsters.json`: stat blocks as printed. Every template fights in `SimulationTests` (every template against a fighter) and golden numbers are checked in `RulepackTests.MonsterStatBlocks_Golden`. Attacks, Multiattack, on-hit riders, Recharge, uses per day and spell lists are data run by the common engine; the status column lists what is not mechanised (README deviations 29–30).

| Feature | SRD page | Handler | Tests | Status |
| --- | --- | --- | --- | --- |
| Animated Armor (CR 1) | 259 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Bandit (CR 1/8) | 261 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Bandit Captain (CR 2) | 261 | data | `CombatTests.Multiattack_RunsItsSequence_ThenStops`<br>`SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Bat (CR 0) | 345 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Berserker (CR 2) | 263 | data | `CombatTests.BloodiedFury_And_Frenzy_GiveAdvantageWhileBloodied`<br>`SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Black Bear (CR 1/2) | 345 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Boar (CR 1/4) | 346 | data | `CombatTests.BloodiedFury_And_Frenzy_GiveAdvantageWhileBloodied`<br>`SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Partial: Gore charge rider not mechanised |
| Brown Bear (CR 1) | 346 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Bugbear Warrior (CR 1) | 272 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Partial: Abduct text only (Advantage vs. grappled target is applied) |
| Commoner (CR 0) | 275 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Partial: Training text only |
| Constrictor Snake (CR 1/4) | 346 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Crocodile (CR 1/2) | 347 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Partial: Hold Breath text only |
| Cultist (CR 1/8) | 278 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Cultist Fanatic (CR 2) | 278 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Partial: Spells outside the seed list omitted |
| Dire Wolf (CR 1) | 347 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Ghoul (CR 1) | 288 | data | `CombatTests.Ghoul_Claw_ParalysesOnAFailedSave_AndTheSaveRepeatsAtTurnEnd`<br>`SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Giant Boar (CR 2) | 349 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Partial: Gore charge rider not mechanised |
| Giant Centipede (CR 1/4) | 349 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Giant Rat (CR 1/8) | 353 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Giant Spider (CR 1) | 353 | data | `CombatTests.Recharge_RollsAtTurnStart_AndRestoresOnAHighRoll`<br>`SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Partial: Web has no object to destroy; Spider Climb, Web Walker text only |
| Giant Venomous Snake (CR 1/4) | 354 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Giant Wolf Spider (CR 1/4) | 355 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Partial: Spider Climb text only |
| Gnoll Warrior (CR 1/2) | 289 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Partial: Rampage not mechanised |
| Goblin Boss (CR 1) | 290 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Partial: Redirect Attack not mechanised |
| Goblin Minion (CR 1/8) | 290 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Goblin Warrior (CR 1/4) | 290 | data | `RulepackTests.MonsterStatBlocks_Golden`<br>`SpellTests.HoldPerson_ParalysesHumanoids_ButNotFeyGoblins`<br>`SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Guard (CR 1/8) | 296 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Guard Captain (CR 4) | 296 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Hobgoblin Captain (CR 3) | 299 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Partial: Aura of Authority not mechanised |
| Hobgoblin Warrior (CR 1/2) | 298 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Knight (CR 3) | 302 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Kobold Warrior (CR 1/8) | 302 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Partial: Sunlight Sensitivity not mechanised |
| Mastiff (CR 1/8) | 357 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Noble (CR 1/8) | 312 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Ogre (CR 2) | 312 | data | `RulepackTests.MonsterStatBlocks_Golden`<br>`SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Ogre Zombie (CR 2) | 344 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Owlbear (CR 3) | 313 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Priest (CR 2) | 316 | data | `SpellTests.MonsterSpellcaster_CastsItsListedSpells`<br>`RulepackTests.SpawnMonster_Spellcasters_GetFreeSpellsAndPools`<br>`SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Partial: Divine Aid bonus action not mechanised; spells outside the seed list omitted |
| Priest Acolyte (CR 1/4) | 316 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Partial: Divine Aid bonus action not mechanised; spells outside the seed list omitted |
| Rat (CR 0) | 359 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Scout (CR 1/2) | 322 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Shadow (CR 1/2) | 322 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Partial: Strength drain, Shadow Stealth, Sunlight Weakness, Amorphous not mechanised |
| Skeleton (CR 1/4) | 325 | data | `RulepackTests.Skeleton_And_Zombie_DefencesMatchTheStatBlocks`<br>`SpellTests.TurnUndead_FrightensAndIncapacitatesUndead_SearUndeadBurnsThem_DamageEndsIt`<br>`SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Spy (CR 1) | 329 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Stirge (CR 1/8) | 329 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Partial: Attachment not mechanised |
| Swarm of Bats (CR 1/4) | 361 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Partial: Space sharing not modelled |
| Swarm of Rats (CR 1/4) | 362 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Partial: Space sharing not modelled |
| Tough (CR 1/2) | 332 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Venomous Snake (CR 1/8) | 363 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Warrior Infantry (CR 1/8) | 336 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Warrior Veteran (CR 3) | 337 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Wight (CR 3) | 341 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Partial: Life Drain max-HP reduction and zombie raising, Sunlight Sensitivity not mechanised |
| Wolf (CR 1/4) | 364 | data | `CombatTests.PackTactics_GivesAdvantage_WhenAnAllyIsAdjacentToTheTarget`<br>`SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Worg (CR 1/2) | 342 | data | `SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |
| Zombie (CR 1/4) | 343 | data | `HealthTests.UndeadFortitude_SavesTheZombie_UnlessRadiantOrCrit`<br>`RulepackTests.Skeleton_And_Zombie_DefencesMatchTheStatBlocks`<br>`SimulationTests.EveryMonsterTemplate_CanFightAFighter_WithoutErrors` | Done |

## Data and loader

| Feature | SRD page | Handler | Tests | Status |
| --- | --- | --- | --- | --- |
| Rulepack loading, cross-reference validation | — | `Rulepack.LoadFrom`, `TryLoad` | `RulepackTests.Loads_WithNoValidationProblems`<br>`RulepackTests.SeedContent_MeetsTheRequiredCounts`<br>`RulepackTests.EveryRecord_CitesItsSrdPage`<br>`RulepackTests.TryLoad_MissingDirectory_ReportsAProblem`<br>`RulepackTests.Validation_CatchesBrokenCrossReferences` | Done |
| Weapons and armor tables | 89–92 | `weapons.json`, `armor.json` | `RulepackTests.WeaponTable_Golden`<br>`RulepackTests.WeaponRanges_Golden`<br>`RulepackTests.ArmorTable_Golden` | Done |
| Errata patches | — | `rules_patches.json`, `Rulepack.Patches` | `RulepackTests.RulesPatches_AreLoadedAndVersioned` | Done |
| Monster spawning (average or rolled HP, pools, spell lists) | 254–257 | `Rulepack.SpawnMonster` | `RulepackTests.SpawnMonster_UsesAverageHp_OrRollsDeterministically`<br>`RulepackTests.SpawnMonster_CopiesActions_SoTemplatesStayPristine`<br>`RulepackTests.SpawnMonster_Spellcasters_GetFreeSpellsAndPools` | Done |
| API guide snippets compile and run | — | `engine/src/Dm.Core/Rules/README.md` | `ReadmeSnippetsTests.Snippet1_LoadTheRulepack`<br>`ReadmeSnippetsTests.Snippet2_BuildCharactersAndMonsters`<br>`ReadmeSnippetsTests.Snippet3_ChecksOutsideCombat`<br>`ReadmeSnippetsTests.Snippet4_RunAFight`<br>`ReadmeSnippetsTests.Snippet5_CommandsByHand`<br>`ReadmeSnippetsTests.Snippet6_ImprovisedActions`<br>`ReadmeSnippetsTests.Snippet7_RestsAndSaveGames` | Done |
