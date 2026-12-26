"""Only derived joint QA metrics persist. Reference motion is read locally for comparison."""
from pathlib import Path
import tempfile,sys,subprocess,json
src=Path(__file__).resolve().parent
repo=src.parents[3]
tools=repo/'Tools/DarkerReference'
sys.path.insert(0,str(tools))
import mob_study as ms
folder=repo/'Logs/acceptance/executioner-motion-1222'/sys.argv[1]
root=Path('D:/DarkAndDarker-tools/FModel-nov-2026/app/Output/Exports/DungeonCrawler/Content/DungeonCrawler/Characters/Monster')
ref={'Idle':'Skeleton/SkeletonGuardman/SkeletonGuardman_Idle','Death':'Skeleton/SkeletonGuardman/SkeletonGuardman_Death','Run':'Skeleton/SkeletonChampion/SM_Skeleton_Champion_Run',
'DashThrust':'SpectralKnight/AS_SpectralKnight_Attack_RushThrust_Launch','Spin':'SpectralKnight/AS_SpectralKnight_Attack_LongRange_Transverse','Diagonal':'SpectralKnight/AS_SpectralKnight_Attack_TurnSlash_Down_Slash1_1','Overhead':'SpectralKnight/AS_SpectralKnight_LongRange_Attack_Vertically'}
joints=[n+side for side in ['r','l'] for n in ('upperarm_','lowerarm_','hand_')]
with tempfile.TemporaryDirectory() as tmp:
    for name,p in ref.items():
        d,s=p.rsplit('/',1)
        file=next((root/d).rglob(s+'.psa'))
        c=ms.read_psa(file)
        b=c['bones'];ix={k['name'].lower():i for i,k in enumerate(b)}
        frames=[]
        for i in range(c['frames']):
            pose=ms.world_pose(b,c['keys'][i*len(b):(i+1)*len(b)],(False,True))
            frames.append(dict(t=i/30,p=[pose[ix[k]][0] for k in joints],axes={k:{'up':ms.qrot(pose[ix[k]][1],(1,0,0))} for k in ['hand_r','hand_l']}))
        (Path(tmp)/(name+'.json')).write_text(json.dumps(dict(joints=joints,frames=frames,clip=name,source=file.name,hz=30)))
    subprocess.run([sys.executable,str(tools/'motion_qa.py'),str(folder/'sticks'),'--ref',tmp,'--out',str(folder/'qa.md')],check=True)

