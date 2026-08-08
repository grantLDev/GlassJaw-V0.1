### This game must have the following fight mechanics and feel.

#### Feel:

Snappy punches, like how it would feel to really be bare-knuckle or light glove boxing. I want there to be little room for error in defense (the gaurd) and offense (the strikes). Must feel strategic and brutal.

Every single strike should be different, fully physics driven, with precision. Not a system that reads your mouse motion and then picks from a few punch "types" — I want the actual arm/fist to be a physics object that the mouse is driving directly, so the outcome is whatever the physics produces, not whatever the closest matching animation is. This is the Half Sword approach and it's the direction now, not the archetype-classifier idea from earlier notes.

Easy footwork/ player movment. The user should not have to worry about the physics of their players movement. Just moving around the ring should be simple (WASD). The only real physics based movement where precision matters is the striking and where the strikes land (off-balance, damage) — though movement speed/direction should still feed into strike momentum like it does in Half Sword (stepping into a punch should hit harder).

No health bar or stamina bar. Everything is feel. If the user spams a ton of strikes one after another, they will get tired, but this is shown through a progressive vignette on the screen, not a bar. The KO and damage is calculated by the actual physics force of the strike at impact, and the area it hit (jaw, liver, back of head are critical points for more damage). Fighters get weaker over-time and can take less and less damage from strikes, but a real KO requires some kind of clean strike to a critical area.

First person camera is good for the start, and stays the default. The camera should function in a very similar way to the camera in Half Sword. Where there is an intuitive soft-lock onto the opponent, but also aiming or dragging in a sense the camera to get more precise striking aiming. Later on, once the core fighting feels right, add a third-person soft-lock camera as another way to play — same soft-lock idea, just from behind/beside the fighter instead of through their eyes.

Head movement and guard type / position also should be controllable by the user, but easy enough to make the game still simple.

Engine: Unity.

#### Mechanics:

Most important mechanic to nail is the punching diction and specs, and it's fully physics based now — not gesture classification. The user should be able to control each fist individually. Left fist is left mouse button, and right is the right button. The guard manipulation maybe could be both held down but think about this for the easiest and most intuitive system for this. The user should be physically swinging their fists with the mouse, no click to punch, and no "the game figures out what kind of punch this was" step either. The system is:

     click and hold --> mouse movement directly drives the fist as a physics object in real time --> the resulting path, speed, and force ARE the punch, with no in-between classification --> impact force and target zone are read straight off the physics collision at the moment of contact.

This whole system should be very fast and reactive, while being very smooth and hard to mess up in terms of controls — but the actual outcome of any given strike should be as unpredictable and precise as real physics, not smoothed toward a fixed set of "punch types." It is not like the user makes the punch, then once they are done, the player punches, its all happening together — same as before, just fully physics-driven now instead of gesture-classified.