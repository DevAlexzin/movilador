// Alex Mobile USB bridge. GPL-3.0. Uses iPhone Link 5.1.0 by Kelvin Daniyar.
use iphone_link_apple::{mirror, physical_stream::{self,PhysicalHidCommand as Hid},usbmux};
use std::{io::{self,BufRead,Write},time::Duration,thread};

fn command(line:&str) {
    let mut fields=line.split_whitespace();
    let cmd=match fields.next() {
        Some(v @ ("down"|"up")) => {
            let mut number=|| fields.next()?.parse::<u16>().ok();
            let (Some(x),Some(y))=(number(),number()) else { return };
            Hid::Touch {contact:v=="down",x,y}
        },
        Some("keys") => {
            let Ok(usages)=fields.take(6).map(str::parse::<u8>).collect::<Result<Vec<_>,_>>() else {return};
            Hid::KeyboardUsages{usages}
        },
        Some("home")=>Hid::HomeCombo,
        Some("refresh")=>{mirror::request_live_pli();return},
        _=>return
    };
    if !physical_stream::enqueue_physical_hid_command(cmd) {eprintln!("HID");}
}
fn main(){
    let Ok(devices)=usbmux::list_connected_usb_devices(Duration::from_secs(3)) else {eprintln!("USB"); return};
    let mut usb=devices.iter().filter(|d|d.connection_type=="USB");
    let Some(phone)=usb.next() else {eprintln!("USB");return};
    if usb.next().is_some(){eprintln!("USB");return}
    let (tx,rx)=std::sync::mpsc::sync_channel(16);
    let _=physical_stream::ALEX_STREAM.set(tx);
    let _guard=mirror::LiveClientGuard::enter();
    let (quit,stop)=std::sync::mpsc::channel();
    let closed=quit.clone();
    thread::spawn(move||{
        let mut pipe=io::stdout().lock();
        for (kind,packet) in rx {
            if pipe.write_all(&[kind]).and_then(|_|pipe.write_all(&(packet.len() as u32).to_le_bytes()))
                .and_then(|_|pipe.write_all(&packet)).and_then(|_|pipe.flush()).is_err(){break}
        }
        let _=closed.send(());
    });
    thread::spawn(move||{
        for line in io::stdin().lock().lines().map_while(Result::ok) {
            if line=="stop"{break}
            command(&line);
        }
        let _=quit.send(());
    });
    mirror::start_real_physical_usb_screen(&phone.serial_udid);
    while stop.recv_timeout(Duration::from_millis(300)).is_err(){
        match mirror::current_screen_phase().as_str(){
            "error"|"idle"=>{eprintln!("STREAM");break},
            _=>()
        }
    }
    mirror::global_stop_screen();
    mirror::wait_previous_physical_worker_exit(1000);
}
