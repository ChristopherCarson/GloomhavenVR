#!/usr/bin/env python3
"""Execute production hand admission, queued recovery and wanted-slot methods.

The native game/Unity boundary is explicit in Boundaries.cs. This portable fixture
does not run the game-owned ownership callback or render headset pixels. The local
--native-story companion executes the original StoryController finish/lock bodies
and native card-commit gate with explicit GUI/roster/scheduler ports. Hardware
logs and the retained original decompile establish that callback's foreign-hand
output; the fixture supplies it and executes the actual mod recovery end to end.

It also executes the production deciding-hand chain, CurrentHand and the focus pin
for an action another player's card hands to a local character (the Voidwarden's
"an ally performs ..." abilities). The native hand-over state is a declared port;
which hand the board's commit seams then read is production code.

The same chain is executed for a start-of-turn ability (the Voidwarden's Signs of the
Void), which the game resolves after hiding the hands and before presenting the acting
character's. The rules-side initiator and the native hand visibility are declared ports.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import signal
import subprocess
import sys
import tempfile

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / 'scripts'))
from town_run_retention import cleanup_completed_run


def method(source, signature):
    start = source.index(signature)
    at = source.index('{', start)
    depth, end = 1, at + 1
    while depth:
        depth += (source[end] == '{') - (source[end] == '}')
        end += 1
    return source[start:end]


def expression(source, signature):
    """An expression-bodied member, retained verbatim through its terminating semicolon."""
    start = source.index(signature)
    return source[start:source.index(';', start) + 1]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--native-story', action='store_true',
                        help='Local companion using the read-only original StoryController bodies')
    args = parser.parse_args()
    parent = ROOT / '.planning/debug/selection-latejoin'
    parent.mkdir(parents=True, exist_ok=True)
    run = Path(tempfile.mkdtemp(prefix='run-', dir=parent))
    project = run / 'project'
    project.mkdir()
    for path in Path(__file__).parent.glob('*.cs*'):
        shutil.copyfile(path, project / path.name)
    api_path = ROOT / 'src/GloomhavenVR/Cards/CardsGameApi.cs'
    flow_path = ROOT / 'src/GloomhavenVR/Cards/Driver/CardsDriver.6.Flows.cs'
    update_path = ROOT / 'src/GloomhavenVR/Cards/Driver/CardsDriver.2.Update.cs'
    focus_path = ROOT / 'src/GloomhavenVR/Board/CharacterFocus.cs'
    api, flow, update, focus = (p.read_text() for p in (api_path, flow_path, update_path, focus_path))
    api_signatures = ['internal static CardsHandUI? ActiveHand(', 'internal static CPlayerActor? SelectionHandDrift(', 'internal static bool SwitchHandTo(',
                      'internal static CardsHandUI? CommandedActorHand(', 'internal static CardsHandUI? TurnStartBonusHand(']
    driver_signatures = ['private void PumpSelectionHandSwitch(', 'private void UpdateWantedSlots(', 'private bool PlacementIsOffered(']
    if args.native_story:
        api_signatures.append('internal static bool IsCardCommitBlocked(')
        driver_signatures.append('private void UpdateOverlayGate(')
    api_methods = '\n'.join(method(api, s) for s in api_signatures) + '\n' + expression(api, 'internal static CardsHandUI? DecidingHand(')
    driver_methods = '\n'.join(method(flow, s) for s in driver_signatures) + '\n' + method(update, 'private CardsHandUI? CurrentHand(')
    focus_members = '\n'.join((method(focus, 'internal static CPlayerActor? TurnActor'),
                               expression(focus, 'private static CPlayerActor? TurnOwnerOf('),
                               method(focus, 'internal static CPlayerActor? PinnedActor')))
    assert 'PumpSelectionHandSwitch();' in method(update, 'private void TickInteractionsAndStatus(')
    (project / 'ProductionApi.cs').write_text('using System.Collections.Generic; using ScenarioRuleLibrary; using GloomhavenVR.Core; namespace GloomhavenVR.Cards; internal static partial class CardsGameApi {\n' + api_methods + '\n}')
    (project / 'ProductionDriver.cs').write_text('using ScenarioRuleLibrary; using UnityEngine; using GloomhavenVR.Core; namespace GloomhavenVR.Cards; internal sealed partial class CardsDriver {\n' + driver_methods + '\n}')
    (project / 'ProductionFocus.cs').write_text('using ScenarioRuleLibrary; using GloomhavenVR.Cards; using GloomhavenVR.Core.Events; namespace GloomhavenVR.Board; internal static partial class CharacterFocus {\n' + focus_members + '\n}')
    (run / 'source-manifest.json').write_text(json.dumps({str(p.relative_to(ROOT)): hashlib.sha256(p.read_bytes()).hexdigest() for p in (api_path, flow_path, update_path, focus_path)}, indent=2) + '\n')
    if args.native_story:
        native_path = ROOT / 'decompiled/GH.Runtime/StoryController.cs'
        native = native_path.read_text()
        native_methods = '\n'.join(method(native, signature) for signature in (
            'private void OnFinishShow(', 'private void ShowNext(',
            'private void TryBlockedUpdate(', 'private void TryUnblockedUpdate('))
        (project / 'NativeStory.cs').write_text('using FFSNet; using ScenarioRuleLibrary; internal sealed partial class StoryController {\n' + native_methods + '\n}')
        (run / 'native-source-manifest.json').write_text(json.dumps({str(native_path.relative_to(ROOT)): hashlib.sha256(native_path.read_bytes()).hexdigest()}, indent=2) + '\n')
    dotnet = os.environ.get('DOTNET') or shutil.which('dotnet') or str(Path.home() / '.dotnet/dotnet')
    command = [dotnet, 'run', '--project', str(project / 'SelectionLateJoin.csproj'), '-c', 'Release']
    if args.native_story:
        command.append('-p:DefineConstants=NATIVE_STORY_PROOF')

    def execute(label):
        log = run / (label + '.log')
        with log.open('w') as stream:
            stream.write(f'evidence: {run}\n')
            stream.flush()
            process = subprocess.Popen(command, stdout=stream, stderr=subprocess.STDOUT, start_new_session=True)
            try:
                result = process.wait(timeout=90)
            finally:
                try: os.killpg(process.pid, signal.SIGKILL)
                except ProcessLookupError: pass
                process.wait()
                print(cleanup_completed_run('selection-latejoin', process.returncode, log, ROOT, process_reaped=True), flush=True)
        return result, log.read_text()

    status, output = execute('positive')
    print(output, end='')
    if status: return status
    controls = [
        ('foreign-selection-refusal', 'ProductionApi.cs', 'selected = null;', 'if (bool.Parse("true")) return null; selected = null;', 'Latejoin must resolve the newly owned hand'),
        ('candidate-ownership', 'ProductionApi.cs', 'actor != null && !actor.IsDead && ControlsActor(actor)', 'actor != null && !actor.IsDead', 'Latejoin must resolve the newly owned hand'),
        ('native-phase', 'ProductionApi.cs', 'if (PhaseManager.PhaseType != CPhase.PhaseType.SelectAbilityCardsOrLongRest)', 'if (bool.Parse("false"))', 'Native non-selection phases must prevent'),
        ('live-queue-revalidation', 'ProductionDriver.cs', 'CPlayerActor? fresh = CardsGameApi.SelectionHandDrift();', 'CPlayerActor? fresh = drift;', 'Queued recovery must revalidate'),
        ('modal-admission', 'ProductionDriver.cs', 'if (WorldUI.ModalFallback.BlockingWindowModalActive)', 'if (bool.Parse("false"))', 'A genuine blocking modal must defer'),
        ('native-decision', 'ProductionApi.cs', 'if (DecidingHand() != null)', 'if (bool.Parse("false"))', 'A genuine deciding flow must retain'),
        ('commanded-claim', 'ProductionApi.cs', '?? CommandedActorHand();', ';', "must present its own hand"),
        ('commanded-seat', 'ProductionApi.cs', '&& c.ThisPlayerHasTurnControl && ControlsActor(actor))', '&& ControlsActor(actor))', 'The seat the game is not asking'),
        ('commanded-turn-owner-hand', 'ProductionApi.cs', 'if (presented == null || !IsLocalHand(presented))', 'if (bool.Parse("true"))', "the turn owner's presented hand must stay"),
        ('commanded-pin', 'ProductionFocus.cs', 'acting = commanded != null ? commanded.PlayerActor : null;', 'acting = null;', 'must pin the view'),
        ('turn-start-claim', 'ProductionApi.cs', '?? TurnStartBonusHand()', '', 'must be presented, or its confirm is unreachable'),
        ('turn-start-seat', 'ProductionApi.cs', '&& c != null && c.ThisPlayerHasTurnControl)', '&& c != null)', 'A seat the game is not asking'),
        ('turn-start-ownership', 'ProductionApi.cs', '&& ControlsActor(turn) ', ' ', 'does not own must not be claimed'),
        ('turn-start-chain', 'ProductionApi.cs', '&& GameState.SkipNextPhase', '', 'Only a bonus raised from the start of a turn'),
        ('turn-start-hidden-leftover', 'ProductionApi.cs', '!handsShown || ', '', 'A hidden leftover hand of the same player'),
        ('turn-start-shown-hand', 'ProductionApi.cs', 'if (!handsShown || leftover == null || !IsLocalHand(leftover))', 'if (bool.Parse("true"))', 'deliberately shows this player'),
    ]
    if args.native_story:
        controls += [
            ('native-story-card-gate', 'ProductionApi.cs', 'if (story != null && story.IsVisible)', 'if (bool.Parse("false"))', 'A visible native story must suppress placement'),
            ('native-story-unlock', 'NativeStory.cs', 'if (isBlockedUpdate)', 'if (bool.Parse("false"))', 'Successful native story completion must release both original locks'),
        ]
    for label, name, old, new, expected in controls:
        path = project / name
        original = path.read_text()
        assert original.count(old) == 1, label
        path.write_text(original.replace(old, new))
        try:
            status, output = execute(label)
            if status == 0 or expected not in output or 'error CS' in output:
                print(output, end='')
                raise RuntimeError(f'{label} did not fail for its intended behavior')
            print(f'Selection latejoin causal control: {label} failed as expected.')
        finally:
            path.write_text(original)
    print(f'evidence: {run}')
    return 0


if __name__ == '__main__':
    sys.exit(main())
