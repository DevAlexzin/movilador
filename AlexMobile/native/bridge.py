"""Adapt the pinned upstream library to use local packet pipes instead of its desktop and audio DLL."""
from pathlib import Path
import shutil
src = Path(__file__).resolve().parent
root = Path('crates/iphone-link-apple/src')
(root/'bin').mkdir(exist_ok=True)
shutil.copy(src/'bridge.rs',root/'bin/AlexUSB.rs')
p=root/'physical_stream.rs'
s=p.read_text()
def replace(start,end,new):
    global s
    a=s.index(start)
    b=s.index(end,a)
    s=s[:a]+new+s[b:]
replace('    struct CoreDeviceAudioSessionGuard;', '    let mut audio_stream_started', '')
replace('    let mut audio_first_pkt_notified', '        let (_, audio_call_uuid)', '    if !gate_only {\n')
replace('                            iphone_link_audio::global_zero_double_audio_guard()', '                            crate::diag_log::record(\n                                "coredevice_audio",\n                                &format!(\n                                    "audio_started', '')
replace('                                    let _ = iphone_link_audio::push_global_coredevice_audio_au', '                            }\n                        }\n                        continue;', '''                                    if let Some(tx)=ALEX_STREAM.get(){let _=tx.try_send((2,au_bytes.to_vec()));}
                                }
''')
mark='                                crate::mirror::global_on_physical_video_frame(complete_au, has_key);'
assert s.count(mark)==1
s=s.replace(mark,'''                                if let Some(tx)=ALEX_STREAM.get(){
                                    let mut packet=Vec::new();
                                    if has_key {
                                        for n in [&depack.vps,&depack.sps,&depack.pps].into_iter().flatten(){
                                            packet.extend_from_slice(&[0,0,0,1]);
                                            packet.extend_from_slice(n);
                                        }
                                    }
                                    packet.extend_from_slice(&complete_au);
                                    if tx.try_send((1,packet)).is_err(){crate::mirror::request_live_pli();}
                                }
'''+mark)
s+='\npub static ALEX_STREAM: OnceLock<mpsc::SyncSender<(u8, Vec<u8>)>> = OnceLock::new();\n'
p.write_text(s)
# Reconnect only to the selected USB device. Never pick another phone or network.
s=p.read_text()
replace('                    if let Some(any_usb) =', '                }\n                Err(e) => {\n                    last_err = format!("usbmuxd list:', '')
p.write_text(s)
