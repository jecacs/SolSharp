// Generated with solana-message 6.0.0 (SDK 3904641b), loader-v3-interface 9.0.0 (a7cccb30), wincode 0.6.3.
// From this directory: cargo run --manifest-path Cargo.toml --target-dir /tmp/solsharp-vectors -- .
// No Cargo.lock is committed: direct wire-contract dependencies are exactly pinned in Cargo.toml.
use solana_loader_v3_interface::instruction::UpgradeableLoaderInstruction;
use solana_message::{
    compiled_instruction::CompiledInstruction,
    v1::{Message, TransactionConfig},
    Address, Hash, MessageHeader,
};
use std::{fmt::Write, fs, path::Path};

fn key(index: usize) -> Address {
    let mut bytes = [0; 32];
    bytes[..4].copy_from_slice(&(index as u32).to_be_bytes());
    Address::from(bytes)
}

fn main() {
    let destination = std::env::args().nth(1).expect("output directory");
    let destination = Path::new(&destination);
    fs::create_dir_all(destination).unwrap();
    for count in [64, 65, 96, 97, 128, 129, 255] {
        let message = Message::new(
            MessageHeader {
                num_required_signatures: 1,
                num_readonly_signed_accounts: 0,
                num_readonly_unsigned_accounts: (count - 1) as u8,
            },
            TransactionConfig::default(),
            Hash::default(),
            (0..count).map(key).collect(),
            vec![CompiledInstruction {
                program_id_index: (count - 1) as u8,
                accounts: (1..count - 1).map(|i| i as u8).collect(),
                data: vec![],
            }],
        );
        message.validate().unwrap();
        let bytes = message.serialize();
        let mut hex = String::new();
        for byte in &bytes {
            write!(&mut hex, "{byte:02x}").unwrap();
        }
        fs::write(
            destination.join(format!("v1-{count}.hex")),
            format!("{hex}\n"),
        )
        .unwrap();
        println!("v1-{count}: {} bytes", bytes.len());
    }
    for (name, instruction) in [
        (
            "loader-deploy",
            UpgradeableLoaderInstruction::DeployWithMaxDataLen { max_data_len: 42 },
        ),
        ("loader-upgrade", UpgradeableLoaderInstruction::Upgrade),
        ("loader-close", UpgradeableLoaderInstruction::Close),
    ] {
        let bytes = wincode::serialize(&instruction).unwrap();
        let mut hex = String::new();
        for byte in &bytes {
            write!(&mut hex, "{byte:02x}").unwrap();
        }
        fs::write(destination.join(format!("{name}.hex")), format!("{hex}\n")).unwrap();
        println!("{name}: {hex}");
    }
}
