"""Checks for the local architecture index. Uses an isolated directory and no Unity Editor."""
import json
import os
import sys
import tempfile
import unittest
from unittest import mock
from pathlib import Path

sys.path.insert(0,str(Path(__file__).resolve().parent))
import update as atlas


class AtlasTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.addCleanup(os.chdir, Path.cwd())
        os.chdir(tmp.name)

    def put(self, path, text=''):
        p = Path(path)
        p.parent.mkdir(parents=True,exist_ok=True)
        p.write_text(text,encoding='utf-8')
        return p

    def test_watch_does_not_scan_or_spawn_while_playing_and_recovers(self):
        atlas.OUT.mkdir(parents=True)
        with (mock.patch.object(atlas, 'WATCHING', True),
              mock.patch.object(atlas, 'fullscreen', return_value=True) as busy,
              mock.patch.object(atlas, 'scan', return_value=([], None, 'v1')) as scan,
              mock.patch.object(atlas, 'refresh', return_value={}) as refresh,
              mock.patch.object(atlas.subprocess, 'run') as run):
            def tick(seconds):
                if busy.return_value:
                    scan.assert_not_called()
                    refresh.assert_not_called()
                    for tool in ('git', 'dotnet'):
                        with self.assertRaises(atlas.RefreshDeferred):
                            atlas.command(tool)
                    run.assert_not_called()
                    busy.return_value = False
                else:
                    (atlas.OUT/'stop').touch()
            with mock.patch.object(atlas.time, 'sleep', side_effect=tick):
                atlas.watch(False)
            refresh.assert_called_once()
            self.assertEqual('v1', atlas.read(atlas.OUT/'published.json')['rev'])

    @unittest.skipUnless(os.name == 'nt', 'Windows startup flags')
    def test_no_console_or_activation_for_child_processes(self):
        sp = atlas.subprocess
        with mock.patch.object(sp, 'run', return_value=sp.CompletedProcess([],0,b'')) as run:
            atlas.command('git','rev-parse','--show-toplevel')
            opts = run.call_args.kwargs
            self.assertTrue(opts['creationflags'] & sp.CREATE_NO_WINDOW)
            self.assertTrue(opts['startupinfo'].dwFlags & sp.STARTF_USESHOWWINDOW)
            self.assertEqual(opts['startupinfo'].wShowWindow, sp.SW_HIDE)

    def test_new_system_uses_nearest_assembly_before_bee_refresh(self):
        p = self.put('Assets/Runtime/Net/Shop/Price.cs')
        definition = self.put('Assets/Runtime/Net/Network.asmdef','{"name":"Network"}')
        parent = self.put('Assets/Runtime/Core.asmdef','{"name":"Core"}')
        _,spec = atlas.assemblies([p,definition,parent])
        self.assertEqual('Network',spec[p.as_posix()])
        _,spec = atlas.assemblies([p,parent])
        self.assertEqual('Core',spec[p.as_posix()])

    def test_tool_discovery_and_deletion(self):
        self.put('Tools/Architecture/atlas.txt','#Test')
        self.put('ProjectSettings/ProjectVersion.txt','m_EditorVersion: 6000.2.5f1')
        self.put('ProjectSettings/EditorBuildSettings.asset','- enabled: 1\n  path: Assets/Game.unity\n')
        p = self.put('Tools/New Tool/build.py')
        self.put('Tools/External/Library/dependency.py')
        self.put('Tools/New Tool/__pycache__/ignore.py')
        d = dict(sources=['Assets/Emberdelve/Runtime/Shop/Price.cs'])
        atlas.systems(d,atlas.inventory()[0])
        self.assertEqual([p.as_posix()], d['folders']['Tools/New Tool'])
        self.assertEqual([0], d['folders']['Runtime/Shop'])
        self.assertEqual(['Assets/Game.unity'],d['scenes'])
        self.assertNotIn('Tools/External/Library', d['folders'])
        p.unlink()
        atlas.systems(d,atlas.inventory()[0])
        self.assertNotIn('Tools/New Tool',d['folders'])

    def test_package_before_and_after_resolution(self):
        self.put('Packages/manifest.json','{"dependencies":{"com.local.test":"1.0"}}')
        path = self.put('Packages/packages-lock.json','{"dependencies":{}}')
        d = dict(externals=[])
        atlas.packages(d)
        self.assertEqual(['com.local.test'],d['unresolved'])
        path.write_text(json.dumps({'dependencies':{'com.local.test':{'version':'1.0','depth':0}}}))
        self.put('Library/PackageCache/com.local.test@abcd/Example.asmdef','{"name":"Example"}')
        d['externals'] = [{'Example':12}]
        atlas.packages(d)
        self.assertFalse(d['unresolved'])
        self.assertEqual({0:12},d['uses']['com.local.test'])



    def test_arrow_follows_current_source_and_disappears_without_evidence(self):
        def sheet():
            return dict(ns=[dict(k='caller', r=[0],s='A',d='note A'),dict(k='target',r=[1],s='B',d='note B')],
                        edges=[[0,1,'legacy text']])
        data=dict(sources=['Assets/A.cs','Assets/B.cs'],pk={})
        for i,j,op,member,label in [(0,1,'subscribe','B.InventoryChanged','инвентарь'),
                                    (1,0,'call','A.StartCombat','бой')]:
            m=sheet()
            atlas.explain.derive(data,m,[(i,j,op,member,17,0)])
            self.assertEqual([[i,j,label]],m['edges'])
            self.assertIn(member,m['ns'][i]['d'])
            self.assertEqual(17,m['relations'][0][3][0]['line'])
        m=sheet()
        atlas.explain.derive(data,m,[])
        self.assertEqual([],m['edges'])
        self.assertNotIn('legacy text',m['ns'][0]['d'])
        self.assertEqual('note A',m['ns'][0]['note'])

    def test_channel_requires_matching_receiver(self):
        def messages(channel):
            d=dict(sources=['Sender.cs','Receiver.cs'],links=[{},{}],maps=[],pk={},scenes=[],uses={},asm={},folders={},
                   signals=[[dict(Role='send',Name='raid',Line=10)],[dict(Role='receive',Name=channel,Line=50)]])
            return list(atlas.explain.collect(d))
        self.assertEqual([],messages('other'))
        self.assertEqual([(0,1,'send','raid',10,50)],messages('raid'))

    def test_scene_script_follows_guid_and_not_filename(self):
        self.put('Assets/Player.cs.meta','guid: 01020304\n')
        scene=self.put('Assets/Lobby.unity','m_Script: {fileID: 11500000, guid: 01020304, type: 3}')
        d=dict(sources=['Assets/Player.cs'],links=[{}],maps=[],pk={},scenes=[scene.as_posix()],uses={},asm={},folders={})
        self.assertTrue(any(f[2]=='slot' for f in atlas.explain.collect(d)))
        scene.write_text('m_Script: {fileID: 11500000, guid: 05060708, type: 3}')
        self.assertFalse(any(f[2]=='slot' for f in atlas.explain.collect(d)))


if __name__ == '__main__':
    unittest.main()

