Quiz-cAnners provides Unity utilities for serialization, rendering, editor tooling,
and runtime inspection. IPEGI lets a type draw its own inspector in the Editor or in
a runtime window.

INSTALLING

Copy this folder into your Unity project's Assets folder. Keep one copy of the
library and its .meta files so assembly and asset references stay intact.

The library builds on Unity 6. uGUI is optional. Installing Unity UI
(com.unity.ugui) enables the Graphic and Image helpers. Core utilities and IPEGI
also compile in a project with Unity's built-in modules alone.

Latest version
https://github.com/quizcanners/Quiz-cAnners

Use IPEGI interface to provide an Inspect() method (Look at some examples).

HOW TO USE IN EDITOR TIME:

	  Anywhere (I usually put it in the same .cs file, right under the class):
	  [PEGI_Inspector_Override(typeof(YourClass))] internal class YourClassDrawer : PEGI_Inspector_Override { }


HOW TO USE IT IN PLAYTIME:

    In MonoBehaviour that implements IPEGI, add the following code:
	pegi.GameView.Window window = new();
	public void OnGUI() =>	window.Render(this, "YOUR HEADER TITLE");
	
