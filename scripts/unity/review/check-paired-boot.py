"""Run a host and guest in separate, idle, isolated desktop Unity projects."""
from pathlib import Path
from contextlib import ExitStack
import argparse
import os
import socket
import subprocess
import tempfile
import time
import xml.etree.ElementTree as ET


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('host', type=Path)
    parser.add_argument('guest', type=Path)
    parser.add_argument('--bash', default='bash')
    parser.add_argument('--results', type=Path, required=True)
    args = parser.parse_args()
    runtime = Path(os.environ.get('XR_RUNTIME_JSON', ''))
    if not runtime.is_file() or 'simulator' not in runtime.name.lower():
        parser.error('Point XR_RUNTIME_JSON at the desktop simulator runtime before running.')
    source = Path(__file__).with_name('BlockiversePairedBootTests.cs')
    projects = [p.resolve(strict=True) for p in (args.host, args.guest)]
    if projects[0] == projects[1] or any(p in source.resolve().parents for p in projects):
        parser.error('Use two different disposable Unity projects, separate from this script.')
    results = args.results.resolve()
    results.mkdir(parents=True, exist_ok=False)
    tag = source.stem
    files = []
    for project in projects:
        dest = project / 'Assets' / 'Blockiverse' / 'Tests' / 'PlayMode' / source.name
        if (project / 'Temp/UnityLockfile').exists() or not (project / 'scripts/unity/run-tests.sh').is_file():
            parser.error('Both isolated projects must be idle and contain the test runner.')
        if (dest.exists() or dest.with_suffix('.cs.meta').exists() or not dest.parent.is_dir() or
                project not in dest.resolve().parents):
            parser.error('Use fresh PlayMode fixture paths in both project copies.')
        files.append(dest)
    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as udp:
        udp.bind(('127.0.0.1', 0))
        port = udp.getsockname()[1]
    stub = source.read_bytes()
    created = []
    try:
        for dest in files:
            with dest.open('xb') as output:
                output.write(stub)
                created.append(dest)
        with tempfile.TemporaryDirectory(prefix='BlockiversePeers-') as directory, ExitStack() as stack:
            work = Path(directory)
            (work / 'start').touch()
            processes = []
            for i, role in enumerate(['host', 'guest']):
                log = stack.enter_context((results / (role + '.log')).open('xb'))
                env = dict(os.environ, BLOCKIVERSE_PEER_ROLE=role, BLOCKIVERSE_PEER_DIRECTORY=work.name,
                           BLOCKIVERSE_PEER_PORT=str(port), AGENTICXR_MCP_PORT=str(18958 + i))
                command = [args.bash, 'scripts/unity/run-tests.sh', '--platform', 'PlayMode',
                           '--filter', tag, '--results-name', role, '--results-dir', results.as_posix()]
                process = stack.enter_context(subprocess.Popen(command, cwd=projects[i], env=env,
                                                               stdout=log, stderr=subprocess.STDOUT))
                processes.append(process)
                print('Started', role, 'with the PlayMode runner', flush=True)
            while any(child.poll() is None for child in processes):
                if any(child.poll() not in (0, None) for child in processes):
                    (work / 'failed').touch(exist_ok=True)
                time.sleep(.5)
            if any(child.returncode for child in processes) or not (work / 'restored').is_file():
                raise RuntimeError('Review host.log and guest.log for the failing condition.')
            for role in ('host', 'guest'):
                tree = ET.parse(results / (role + '.xml'))
                cases = tree.findall('.//test-case')
                if (len(cases) != 1 or cases[0].get('result') != 'Passed' or
                        cases[0].get('name') != 'SharedPlayAcrossTwoBootInstances'):
                    raise RuntimeError('Missing or unsuccessful paired Boot check for ' + role)
            print('Two Boot profiles finished and the shared save was restored.', flush=True)
    finally:
        for dest, project in zip(created, projects):
            if not (project / 'Temp/UnityLockfile').exists() and dest.is_file() and dest.read_bytes() == stub:
                dest.unlink()
                dest.with_suffix('.cs.meta').unlink(missing_ok=True)


if __name__ == '__main__':
    main()
