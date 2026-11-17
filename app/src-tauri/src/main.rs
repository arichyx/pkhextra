// Prevents additional console window on Windows in release, DO NOT REMOVE!!
#![cfg_attr(not(debug_assertions), windows_subsystem = "windows")]
// 可执行文件叫 PKHeXtra（Dock 里显示的名字），不是蛇形命名
#![allow(non_snake_case)]

fn main() {
    app_lib::run()
}
