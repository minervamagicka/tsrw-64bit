# TSRW 64-Bit
Hub for my TSRW 64-Bit mod, which is a script file that patches the old 32-bit .exe and .dlls in order to have the program run in 64 bit, because why in God's earth is it not already 64 bit holy shit lol

This script patches TSRW version 2_0_88, which is widely considered to be the most-stable version of TSRW for specifically working in TS3. I don't know if this patch will work on other versions of TSRW, nor do I really intend to support them either since this patch is meant to support the TS3 CC community specifically.

This does NOT add any new features to TSRW; it just switches the program to 64 bit rather than 32 bit, and modifies the necessarily .dlls to make sure there are no errors because of said switch. For better or for worse, this script just gives you TSRW as-is, lol.

## Build Requirements
- [de4dot (& dnlib.dll)](https://github.com/Robert-McGinley/de4dot-Installer) - hard requirements, this literally does all the work pretty much lmao
- s3pe's `squishinterface_x64.dll` - either you installed S3PE via the installer, or edit the script to point at your portable copy
- An existing installation of [TSRW 2_0_88](https://simfileshare.net/download/206613/) - because I don't want them jumping me for posting shit on github, you'll need your own copy of TSRW already from an 'official' source ;)

## Build Instructions
You'll need to first configure `convert_x64.ps1` to have your directory for de4dot.exe and dnlib.dll, but other than that, so long as you installed TSRW to the default location, this script *should* just work if you run it in Powershell, and you'll have a `TSR Workshop x64` folder in your Documents folder on your main drive which will contain the patched 64-bit .exe once it's finished, with all the patched .dlls moved over correctly. You'll know if it worked when, on the TSRW splash screen, you see the little (x64) next to the version number.

## AI Disclosure
I wrote this powershell script myself, but an AI coding agent was used to run `ilspycmd` and decompile the .exe and obfuscated .dlls so I could figure out what needed to be flipped to convert the program to 64 bit. This script does NOT inject any AI-assisted or AI-written code into TSRW; it only instructs the application to run in 64 bit, and changes some internal flags and configs to prevent errors when doing so.
