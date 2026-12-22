"""Sends every message of the mod through the LECE host that is installed, loaded the way the game loads it.

The unit tests cannot see what this sees: in the game LECE runs with its own copy of System.Text.Json, so attributes of
System.Text.Json on the mod's types do nothing there (1.0.1 lost every craft to that).

    python tools/wire-check/check.py [--host <LocalExile>/Client/nativemods-host] [--client <vaalforged-crafting.Client.dll>]

Without --host it takes the pathOfExileClient of the workspace's vaalytics.config.json. The host is copied to a temporary folder
and only read. Exit code 0: all messages arrive, or there is no host to check with (SKIPPED); 1: something is wrong.
Build the client half first; Windows only.
"""
import argparse
import ctypes
import json
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parent.parent
CLIENT = REPO / 'out/Client/Mods/vaalforged-crafting/vaalforged-crafting.Client.dll'
LOAD_ASSEMBLY_AND_GET_FUNCTION = 5  # hostfxr_delegate_type
UNMANAGED_CALLERS_ONLY = ctypes.c_void_p(-1)


def configured_host():
    for folder in REPO.parents:
        config = folder / 'vaalytics.config.json'
        if config.is_file():
            client = json.loads(config.read_text(encoding='utf-8')).get('pathOfExileClient')
            return Path(client) / 'nativemods-host' if client else None
    return None


class Parameters(ctypes.Structure):
    _fields_ = [('size', ctypes.c_size_t), ('host_path', ctypes.c_wchar_p), ('dotnet_root', ctypes.c_wchar_p)]


def run(host, work):
    """Starts the host's own .NET in this process, as LECE's native part does in the game."""
    fxr = ctypes.CDLL(str(host / 'hostfxr.dll'))
    assembly = str(host / 'LocalExile.Client.Host.dll')
    parameters = Parameters(ctypes.sizeof(Parameters), assembly, str(host))
    context, load = ctypes.c_void_p(), ctypes.c_void_p()
    code = fxr.hostfxr_initialize_for_dotnet_command_line(1, (ctypes.c_wchar_p * 1)(assembly), ctypes.byref(parameters), ctypes.byref(context))
    if code != 0:
        raise OSError(f'hostfxr did not start: {code & 0xffffffff:#x}')
    code = fxr.hostfxr_get_runtime_delegate(context, LOAD_ASSEMBLY_AND_GET_FUNCTION, ctypes.byref(load))
    if code != 0:
        raise OSError(f'hostfxr gave no loader: {code & 0xffffffff:#x}')
    entry = ctypes.c_void_p()
    text = ctypes.c_wchar_p
    code = ctypes.WINFUNCTYPE(ctypes.c_int, text, text, text, ctypes.c_void_p, ctypes.c_void_p, ctypes.c_void_p)(load.value)(
        str(host / 'WireCheck.dll'), 'WireCheck.Probe, WireCheck', 'Run', UNMANAGED_CALLERS_ONLY, None, ctypes.byref(entry))
    if code != 0:
        raise OSError(f'the probe was not loaded: {code & 0xffffffff:#x}')
    return ctypes.CFUNCTYPE(ctypes.c_int, text)(entry.value)(str(work))


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('--host', type=Path)
    parser.add_argument('--client', type=Path, default=CLIENT)
    parser.add_argument('--run', type=Path, help=argparse.SUPPRESS)  # the second process, which can be thrown away with its .NET
    args = parser.parse_args()
    if args.run:
        return 1 if run(args.run / 'host', args.run) else 0

    host = args.host or configured_host()
    if sys.platform != 'win32' or host is None or not all((host / f).is_file() for f in ('hostfxr.dll', 'LocalExile.Client.Host.dll')):
        print(f'SKIPPED: there is no LECE host in {host}.')
        return 0
    if not args.client.is_file():
        print(f'The client half is not built: {args.client}')
        return 1
    with tempfile.TemporaryDirectory(prefix='wire-check-', ignore_cleanup_errors=True) as folder:
        work = Path(folder)
        shutil.copytree(host, work / 'host')
        shutil.copy2(args.client, work)
        for name in ('Probe.cs', 'Probe.csproj'):
            shutil.copy2(HERE / name, work)
        build = subprocess.run(['dotnet', 'build', 'Probe.csproj', '-c', 'Release', '--nologo', '-v', 'q', f'-p:HostDir={work / "host"}',
                                '-o', 'built'], cwd=work, capture_output=True, text=True, errors='replace')
        if build.returncode:
            print(build.stdout, build.stderr)
            return 1
        shutil.copy2(work / 'built/WireCheck.dll', work / 'host')
        done = subprocess.run([sys.executable, str(Path(__file__).resolve()), '--run', str(work)])
        result = work / 'result.txt'
        print(result.read_text(encoding='utf-8') if result.is_file() else 'The probe wrote no result.')
        if done.returncode == 0 and result.is_file():
            print('All messages arrive.')
            return 0
        print('FAILED')
        return 1


if __name__ == '__main__':
    sys.exit(main())
