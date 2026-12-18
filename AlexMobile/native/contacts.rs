// Main touchscreen report 0x09, service 257. Identity persists across slot changes.
// Protocol reference: pymobiledevice3/remote/core_device/hid_service.py
pub type Frame = [u8; 58];

pub fn frames(line: &str) -> Option<Vec<(Frame, u64)>> {
    let mut fields = line.split_whitespace();
    let target = match fields.next()? {
        "stick" => Some((fields.next()?.parse::<u8>().ok()?,
                         fields.next()?.parse::<u16>().ok()?,
                         fields.next()?.parse::<u16>().ok()?)),
        "frame" | "move" => None,
        _ => return None,
    };
    let mut report = [0u8; 58];
    report[0] = 9;
    report[2] = 5;
    report[40] = 2;
    let mut seen = [false; 5];
    let mut stick = None;
    while let Some(token) = fields.next() {
        let state = token.parse::<u8>().ok()?;
        let id = state & 63;
        if id >= 5 || seen[id as usize] || (state != id && state != (192 | id)) {
            return None;
        }
        seen[id as usize] = true;
        let offset = 3 + 5 * report[1] as usize;
        let x = fields.next()?.parse::<u16>().ok()?;
        let y = fields.next()?.parse::<u16>().ok()?;
        report[offset] = state;
        position(&mut report, offset, x, y);
        report[1] += 1;
        if state >= 192 && target.map(|t| t.0) == Some(id) {
            stick = Some((offset, x, y));
        }
    }
    if report[1] == 0 { return None; }
    if let Some((_, tx, ty)) = target {
        let (slot, x, y) = stick?;
        let mut middle = report;
        let mut end = report;
        let mid = |a: u16,b: u16| ((a as u32 + b as u32)/2) as u16;
        position(&mut middle, slot, mid(x,tx), mid(y,ty));
        position(&mut end, slot, tx, ty);
        return Some(vec![(report, 8), (middle, 6), (end, 0)]);
    }
    Some(vec![(report, 0)])
}

fn position(report: &mut Frame, offset: usize, x: u16, y: u16) {
    report[offset+1..offset+3].copy_from_slice(&x.to_le_bytes());
    report[offset+3..offset+5].copy_from_slice(&y.to_le_bytes());
}

#[test]
fn stick_preserves_other_fingers() {
    let sequence = frames("stick 0 200 100 194 1000 2000 192 200 500 193 65535 0").unwrap();
    assert_eq!(sequence.len(), 3);
    for ((report,_), y) in sequence.iter().zip([500u16,300,100]) {
        assert_eq!(&report[..9], &[9,3,5,194,232,3,208,7,192]);
        assert_eq!(&report[11..13], &y.to_le_bytes());
        assert_eq!(&report[13..18], &[193,255,255,0,0]);
    }
}

#[test]
fn releases_and_validation() {
    let f = frames("frame 194 100 100 0 101 102 193 22 23 195 1 2 196 5 6").unwrap()[0].0;
    assert_eq!((f[1],f[3],f[8],f[13],f[18],f[23]), (5,194,0,193,195,196));
    for bad in ["frame", "frame 197 1 2", "frame 194 0 1 2 1 1", "stick 4 2 1 192 1 2", "move 194 65536 0"] {
        assert!(frames(bad).is_none());
    }
}
