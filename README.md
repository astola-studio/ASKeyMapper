# ASKeyMapper

**ASKeyMapper** lets you play your favorite Android games and apps on Windows (via **Windows Subsystem for Android (WSA)** or any connected Android device) using your **keyboard and mouse**.

Place virtual buttons right on top of your game screen, bind them to any key, save your layouts with a screenshot, and jump straight into your game!

---

## Download

- **[⬇ Download Latest Release (Windows)](https://github.com/astola-studio/ASKeyMapper/releases/latest)**

Download **`ASKeyMapper.exe`** (or the `.zip` package) from the latest release and double-click to run—no installation required.

---

## Features

- **Simple Setup**: Connects to WSA in one click and works right out of the box on Windows.
- **Visual Control Editor**: Drag and drop controls directly over a screenshot of your game:
  - **👆 Tap / Click**: Press and hold a key to tap or hold a button on screen.
  - **⏳ Hold Key**: Automatically holds a button for a set amount of time.
  - **➡️ Swipe**: Performs a swipe gesture from one point to another.
  - **🕹️ Move (WASD)**: Smooth 8-direction movement joystick for `W / A / S / D` (or Arrow keys).
  - **🎯 Mouse Look**: Hides your mouse cursor and lets you look/aim smoothly with your mouse, just like a PC game! Press `F1` (or `Esc`) anytime to unlock your cursor.
- **Simultaneous Controls**: Move, jump, aim, and shoot all at the same time.
- **Left & Right Mouse Support**: Bind Left Click or Right Click to fire or aim while Mouse Look is active.
- **Window-Aware**: Move or resize your game window freely—your controls automatically adjust to match.
- **Game Profiles**: Save custom layouts per game (including the game's screenshot) and switch between them from the **Profiles** dropdown.

---

## How to Use

### Step 1: Open Your Game in WSA
1. Start **Windows Subsystem for Android (WSA)** and make sure **Developer Mode** is turned on in WSA Settings.
2. Open the game you want to play.

### Step 2: Connect ASKeyMapper
1. Launch **`ASKeyMapper.exe`**.
2. Click **⚡ Quick Connect to WSA** (or choose your device from the **Connected Device** list).
3. Once it shows **🟢 Connected**, click **Next ➡** at the bottom right.

*(Tip: If you are connecting a phone over Wi-Fi for the first time, expand **Advanced** to pair using your pairing code.)*

### Step 3: Set Up Your Controls
1. Your game screen will load automatically (or click **📸 Refresh Screen** to capture the latest view).
2. Choose a control from the right panel (for example, **🕹️ + Move (WASD)**, **👆 + Tap / Click**, or **🎯 + Mouse Look**) and click on the game screen where you want to place it.
3. With any control selected, **just press the key** you want to assign to it!
   - Drag controls around to adjust their position.
   - Press **Delete** to remove a selected control.
   - To bind **Left Click** or **Right Click** (great for shooting in Mouse Look mode), click **🖱️ Left Click** or **🖱️ Right Click** in the right panel.
   - You can also try the built-in **FPS Game** or **MOBA** presets from the **Profiles** dropdown.

### Step 4: Save Your Profile
1. Click **💾 Save** at the top.
2. Type your game's name (for example, `MyShooter`) and click **Save Profile**.
3. Your layout and screenshot are saved together and will appear in the **Profiles** list whenever you come back!

### Step 5: Play!
1. Click **▶ Start Playing**.
2. Click back into your game window and play using your keyboard and mouse!
3. If you are using **Mouse Look**, press your toggle key (default **`F1`**) to hide your cursor and aim freely. Press **`F1`** (or **`Esc`**) again to unlock your cursor.
4. When you're done or want to tweak controls, click **⏸ Stop & Edit**.

---

## Building from Source (Optional)

You only need Windows to build `ASKeyMapper`:
- Double-click **`build.bat`** (or run `.\build.ps1` in PowerShell).
- Your app will be created at **`bin\ASKeyMapper.exe`**.
