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

# Only expose fixed diagnostics to the GUI. Do not print device IDs or pairing data.
def patch(path, before, after):
    file = Path(path)
    text = file.read_text()
    assert text.count(before)==(2 if before.startswith(("let info = proxy","let max_retries")) else 1), before
    file.write_text(text.replace(before, after, 1))

device = Path("crates/local/idevice/src")
patch(device/"lib.rs",
      'let _ = lockdown.start_session(pairing).await;',
      '''if Self::service_name().ends_with("CoreDeviceProxy") {
                    eprintln!("STAGE SESSION");
                    lockdown.start_session(pairing).await?;
                    if let Ok(false) = lockdown.get_developer_mode_status().await {
                        return Err(IdeviceError::UnexpectedResponse("DeveloperModeDisabled".into()));
                    }
                } else {
                    let _ = lockdown.start_session(pairing).await;
                }''')
patch(device/"lib.rs", 'let udid = lockdown', '''if Self::service_name().ends_with("CoreDeviceProxy") {
                if pairing_opt.is_none() { return Err(IdeviceError::PairingRecordNotFound); }
                eprintln!("STAGE SERVICE");
            }
            let udid = lockdown''')
for mark in ['if let Some(sid) = resp.get("SessionID")','let port = resp\n                .get("Port")']:
    patch(device/"services.rs",mark,'''if let Some(err) = resp.get("Error").and_then(|v| v.as_string()) {
                return Err(IdeviceError::UnexpectedResponse(err.to_string()));
            }
            '''+mark)
patch(p,'let clean_udid = sanitize_udid_label(&udid);','eprintln!("STAGE USB");\n    let clean_udid = sanitize_udid_label(&udid);')
patch(p,'let info = proxy.tunnel_info().clone();','eprintln!("STAGE TUNNEL");\n    let info = proxy.tunnel_info().clone();')
patch(p,'let mut rsd_hs = rsd_handshake_from_peer_info(&peer_info);','eprintln!("STAGE DDI");\n        let mut rsd_hs = rsd_handshake_from_peer_info(&peer_info);')
patch(p,'let (_, dev_id_str) = new_random_uuid_bytes_and_str();','eprintln!("STAGE DISPLAY");\n    let (_, dev_id_str) = new_random_uuid_bytes_and_str();')
patch(p,'let max_retries = if had_frames { 3 } else { 1 };','let max_retries = if had_frames { 3 } else { 2 };')
patch(p,'if !sleep_interruptible(&stop, session_gen, 250) {','if !sleep_interruptible(&stop, session_gen, 900 * (attempt + 1) as u64) {')

# A joystick sequence remains pressed until the viewer sends an explicit up.
patch(p,'''PhysicalHidCommand::TouchSequence { .. } => {
                            TOUCH_CONTACT_DOWN.store(false, Ordering::SeqCst);''',
        '''PhysicalHidCommand::TouchSequence { steps } => {
                            TOUCH_CONTACT_DOWN.store(steps.last().map_or(false, |s| s.0), Ordering::SeqCst);''')

shutil.copy(src/'contacts.rs',root/'bin/contacts.rs')
patch(p, 'pub enum PhysicalHidCommand {', '''pub enum PhysicalHidCommand {
    Contacts { reports: Vec<([u8; 58], u64)> },''')
patch(p,'match &env.cmd {','''match &env.cmd {
                        PhysicalHidCommand::Contacts { reports } => {
                            let active = reports.last().is_some_and(|(r,_)|
                                (0..r[1] as usize).any(|i| r[3+5*i] & 0xc0 != 0));
                            TOUCH_CONTACT_DOWN.store(active, Ordering::SeqCst);
                        }''')
patch(p,'match env.cmd {','''match env.cmd {
                            PhysicalHidCommand::Contacts { reports } => {
                                ensure_auth_settle();
                                for (mut report, delay) in reports {
                                    report[44..50].copy_from_slice(&monotonic_ns_48().to_le_bytes()[..6]);
                                    let req = build_uhid_send_xpc(report.to_vec(), UHID_TOUCHSCREEN_SERVICE_ID);
                                    send_xpc_oneway_auto_heal(&router, uhid_port, &mut uhid_xpc,
                                        &req, Some(&mut kb_service_id), "universalhidservice").await?;
                                    sent_this_cmd += 1;
                                    if delay != 0 { std::thread::sleep(Duration::from_millis(delay)); }
                                }
                                Ok(sent_this_cmd)
                            }''')
