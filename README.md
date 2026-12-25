<h1 align="center">Unity Screen Navigator</h1>

[![license](https://img.shields.io/badge/LICENSE-MIT-green.svg)](LICENSE.md)

[日本語ドキュメント(Japanese Documents Available)](README_JA.md)

Library for screen transitions, transition animations, transition history stacking, and screen lifecycle management in Unity's uGUI.

<p align="center">
  <img width="80%" src="https://user-images.githubusercontent.com/47441314/137313323-b2f24a0c-1ee3-4df0-a175-05fba32d9af3.gif" alt="Demo">
</p>

## Table of Contents

<!-- START doctoc generated TOC please keep comment here to allow auto update -->
<!-- DON'T EDIT THIS SECTION, INSTEAD RE-RUN doctoc TO UPDATE -->
<details>
<summary>Details</summary>

- [Overview](#overview)
    - [Features](#features)
    - [Demo](#demo)
- [Setup](#setup)
    - [Requirement](#requirement)
    - [Install](#install)
- [Basic Screen Transition](#basic-screen-transition)
    - [Concept of screens and transitions](#concept-of-screens-and-transitions)
    - [Create page and transition](#create-page-and-transition)
    - [Create modal and transition](#create-modal-and-transition)
    - [Create sheet and transition](#create-sheet-and-transition)
    - [How to wait for the transition](#how-to-wait-for-the-transition)
    - [Getting containers with static methods](#getting-containers-with-static-methods)
- [Screen Transition Animation](#screen-transition-animation)
    - [Setting common transition animations](#setting-common-transition-animations)
    - [Setting transition animation for each screen](#setting-transition-animation-for-each-screen)
    - [Change transition animation according to partner screen](#change-transition-animation-according-to-partner-screen)
    - [Screen transition animation and drawing order](#screen-transition-animation-and-drawing-order)
    - [Create simple transition animations easily](#create-simple-transition-animations-easily)
    - [Implement interactive animation with partner screen](#implement-interactive-animation-with-partner-screen)
    - [Create animation with Timeline](#create-animation-with-timeline)
- [Lifecycle Events](#lifecycle-events)
    - [Lifecycle events of the page](#lifecycle-events-of-the-page)
    - [Lifecycle events of the modal](#lifecycle-events-of-the-modal)
    - [Lifecycle events of the sheet](#lifecycle-events-of-the-sheet)
- [Loading Screen Resources](#loading-screen-resources)
    - [Change the loading method of screen resources](#change-the-loading-method-of-screen-resources)
    - [Use Addressable Asset System for the loading](#use-addressable-asset-system-for-the-loading)
    - [Preloading](#preloading)
- [Error Handling](#error-handling)
- [Other Features](#other-features)
    - [Pop multiple screens at once](#pop-multiple-screens-at-once)
    - [Don't stack pages in history](#dont-stack-pages-in-history)
    - [Change the backdrop of modals](#change-the-backdrop-of-modals)
    - [Close the active modal when the backdrop is clicked](#close-the-active-modal-when-the-backdrop-is-clicked)
    - [Enable interaction during transitions](#enable-interaction-during-transitions)
    - [Disable masking for container](#disable-masking-for-container)
    - [Get information about playing animation information](#get-information-about-playing-animation-information)
    - [Use loaded Prefab instances when loading screens](#use-loaded-prefab-instances-when-loading-screens)
    - [Changing the Behavior of the Modal Backdrop](#changing-the-behavior-of-the-modal-backdrop)
- [FAQ](#faq)
    - [How to make each Screen with Scene instead of Prefab](#how-to-make-each-screen-with-scene-instead-of-prefab)
    - [How to separate view and logic](#how-to-separate-view-and-logic)
    - [How to pass data to each screen](#how-to-pass-data-to-each-screen)
    - [How to reuse popped pages or modals](#how-to-reuse-popped-pages-or-modals)
- [License](#license)

</details>
<!-- END doctoc generated TOC please keep comment here to allow auto update -->

## Overview

#### Features
* You can create pages, modals, tabs and their transitions easily and flexibly.
* Manage screen lifecycle and memory from load to destroy.
* Separated workflow with animators for complex screen transition animations.
* Well-separated library with no extra functions (ex. GUI library, state machine).
* And standard features such as history stacking and click prevention during transitions.

#### Demo
You can play the demo scene with the following steps.

1. Clone this repository.
2. Open and play the following scene.
    * [DemoEntryPoint.unity](Assets/Demo/Core/DemoEntryPoint.unity)

Please note that some of the images used in this demo are from the following free contents.  
For more information, including copyright, please refer to the following website.

* [JewelSaviorFREE](http://www.jewel-s.jp/)

## Setup

#### Requirement
* Unity 6 (6000.0) or higher
* uGUI (UIElements not supported)

The library's public types are in the `UnityScreenNavigator` namespace.

#### Install
1. Open the Package Manager from Window > Package Manager
2. "+" button > Add package from git URL
3. Enter the following to install
   * https://github.com/Haruma-K/UnityScreenNavigator.git?path=/Assets/UnityScreenNavigator#v2

<p align="center">
  <img width="80%" src="https://user-images.githubusercontent.com/47441314/118421190-97842b00-b6fb-11eb-9f94-4dc94e82367a.png" alt="Package Manager">
</p>

Or, open Packages/manifest.json and add the following to the dependencies block.

```json
{
    "dependencies": {
        "com.harumak.unityscreennavigator": "https://github.com/Haruma-K/UnityScreenNavigator.git?path=/Assets/UnityScreenNavigator#v2"
    }
}
```

To pin a version, replace `v2` in the URL with the full commit hash.

## Basic Screen Transition

#### Concept of screens and transitions
Unity Screen Navigator classifies screens into three types: "Page", "Modal" and "Sheet".

"Page" is a screen that transitions in sequence.  
For example, when you transition from the Page A to Page B, Page A will be stacked in the history.  
And when you return from Page B, Page A will be redisplayed with its states intact.

<p align="center">
  <img width="50%" src="https://user-images.githubusercontent.com/47441314/136680850-2aca1977-02c2-4730-a0d8-603934f71c80.gif" alt="Demo">
</p>

"Modal" is a screen that is stacked in a window.  
When it is displayed, all interactions except for the foreground modal will be blocked.

<p align="center">
  <img width="50%" src="https://user-images.githubusercontent.com/47441314/136698982-21ff5172-e38d-4d80-a976-a7ecc511c048.gif" alt="Demo">
</p>

And "Sheet" is used for tab-like GUI.  
History is not managed, and only one active screen is displayed.

<p align="center">
  <img width="50%" src="https://user-images.githubusercontent.com/47441314/136700074-2a4fa134-dc5d-4b72-90d8-f6b12c91fc0f.gif" alt="Demo">
</p>

These screens can be nested.  
And, the area of each screen can be freely specified (not necessarily the entire window).

<p align="center">
  <img width="50%" src="https://user-images.githubusercontent.com/47441314/137634860-ae202ce7-5d2d-48b1-a938-358381d16780.gif" alt="Demo">
</p>

#### Create page and transition
To create the page transition, first attach the "Page Container" component to a GameObject under the Canvas.  
The pages will be displayed to fit it, so adjust the size.

Next, attach the `Page` component to the root GameObject of the page view.  
Place this GameObject under the Resources folder with an arbitrary name.

And call `PageContainer.Push()` with the Resources path to display the page.  
The following is an example of pushing the page placed in `Assets/Resources/ExamplePage.prefab`.

```cs
PageContainer pageContainer;

// Push the page named "ExamplePage" and wait for the transition to finish.
await pageContainer.Push("ExamplePage", true);
```

Also, use `PageContainer.Pop()` to discard the active page and display the previous page.

```cs
PageContainer pageContainer;

// Pop the active page and wait for the transition to finish.
await pageContainer.Pop(true);
```

If you want to skip a certain page when calling `Pop()`, you can [disable stacking to history](#dont-stack-pages-in-history) by using the optional argument.

#### Create modal and transition
To create the modal transition, first attach the "Modal Container" component to a GameObject under the Canvas.  
In general, modals are designed to cover the entire window with their backdrop and block clicks.  
Therefore, the size of the RectTransform of the GameObject should basically be set to match the window size.

Next, attach the `Modal` component to the root GameObject of the modal view.  
This root GameObject will be adjusted to fit the size of the `Modal Container`.  
So if you want to create the modal with margins, create a child GameObject with a smaller size and create the content inside it.

<p align="center">
  <img width="70%" src="https://user-images.githubusercontent.com/47441314/136698661-e4e247b6-7938-4fb5-8f6f-f2897f42eebe.png" alt="Demo">
</p>

Place this GameObject under the Resources folder with an arbitrary name.

And call `ModalContainer.Push()` with the Resources path to display the modal.  
The following is an example of pushing the modal placed in `Assets/Resources/ExampleModal.prefab`.

```cs
ModalContainer modalContainer;

// Push the modal named "ExampleModal" and wait for the transition to finish.
await modalContainer.Push("ExampleModal", true);
```

Also, use `ModalContainer.Pop()` to discard the active modal and display the previous modal.

```cs
ModalContainer modalContainer;

// Pop the active modal and wait for the transition to finish.
await modalContainer.Pop(true);
```

Note that [you can change the modal backdrop](#change-the-backdrop-of-modals) as you like.

#### Create sheet and transition
To create the sheet transition, first attach the "Sheet Container" component to a GameObject under the Canvas.  
The sheets will be displayed to fit it, so adjust the size.

Next, attach the `Sheet` component to the root GameObject of the sheet view.  
Place this GameObject under the Resources folder with an arbitrary name.

Call `SheetContainer.Register()` with the Resources path to create the sheet.  
After it is created, you can change the active sheet by calling `SheetContainer.Show()` with the sheet ID or `SheetContainer.ShowByResourceKey()` with the resource key.  
At this time, if there is already an active sheet, it will be deactivated.

The following is an example of displaying the sheet placed in `Assets/Resources/ExampleSheet.prefab`.

```cs
SheetContainer sheetContainer;

// Instantiate the sheet named "ExampleSheet"
await sheetContainer.Register("ExampleSheet");

// Show the sheet named "ExampleSheet"
await sheetContainer.ShowByResourceKey("ExampleSheet", false);
```

Note that when multiple sheets with the same resource key are instantiated by the `Register()` method, `ShowByResourceKey()` selects the last one added under that key.  
To select a specific sheet, use the sheet ID instead of the resource key, as shown below. If you omit `sheetId`, `Register()` generates a GUID.

```cs
SheetContainer sheetContainer;

// Instantiate the sheet named "ExampleSheet" and get the sheet id.
var sheetId = await sheetContainer.Register("ExampleSheet");

// Show the sheet with sheetId.
await sheetContainer.Show(sheetId, false);
```

Also, to hide the active sheet instead of switching it, use the `Hide()` method.

```cs
SheetContainer sheetContainer;

// Hide the active sheet and wait for the transition to finish.
await sheetContainer.Hide(true);
```

#### How to wait for the transition
Each method for transition returns Unity's `Awaitable`, so you can wait for the transition process to finish with await as follows.

```cs
await pageContainer.Push("ExamplePage", true);
```

Note that the same `Awaitable` instance can be awaited only once.

#### Getting containers with static methods
Each container (`PageContainer`/`ModalContainer`/`SheetContainer`) has static methods to get the instance.

`Of()` finds the nearest container starting at the GameObject of the given `RectTransform` and searching its parents. The `Transform` overload also requires a `RectTransform`.

```cs
var pageContainer = PageContainer.Of(transform);
var modalContainer = ModalContainer.Of(transform);
var sheetContainer = SheetContainer.Of(transform);
```

If the GameObject changes parents, pass `useCache: false` to search again and update the cache.

Also, you can set the `Name` property in the container's Inspector to get the container by its name.  
In this case, use the `Container.Find()` method as follows.

```cs
var pageContainer = PageContainer.Find("SomePageContainer");
var modalContainer = ModalContainer.Find("SomeModalContainer");
var sheetContainer = SheetContainer.Find("SomeSheetContainer");
```

## Screen Transition Animation

#### Setting common transition animations
In default, a standard transition animation is set for each screen type.

You can create a class derived from `TransitionAnimationObject` to create custom transition animation.  
This class has a property and methods to define the animation behavior.

```cs
// Duration (sec).
public abstract float Duration { get; }

// Initialize.
public abstract void Setup();

// Define the state at this time.
public abstract void SetTime(float time);
```

Please refer to [SimpleTransitionAnimationObject](Assets/UnityScreenNavigator/Runtime/Core/Shared/SimpleTransitionAnimationObject.cs) for the practical implementation.

Then, instantiate this Scriptable Object, and assign it to `UnityScreenNavigatorSettings`.  
You can create `UnityScreenNavigatorSettings` from `Assets > Create > Screen Navigator Settings`.

<p align="center">
  <img width="60%" src="https://user-images.githubusercontent.com/47441314/137321487-e2267184-6eba-46a7-9f4e-468176822408.png">
</p>

#### Setting transition animation for each screen
You can also set up different animation for each screen.

Each Page, Modal, and Sheet component has the `Animation Container` property.  
You can set the transition animation to it.

<p align="center">
  <img width="60%" src="https://user-images.githubusercontent.com/47441314/137632127-2e224b47-3ef1-4fdd-a64a-986b38d5ea6a.png">
</p>

You can change the transition animation of this screen by setting the `Asset Type` to `Scriptable Object` and assigning the `TransitionAnimationObject` described in the previous section to `Animation Object`.

Also, you can use the MonoBehaviour instead of the ScriptableObject.  
In this case, first create a class that extends `TransitionAnimationBehaviour` .  
Please refer to [SimpleTransitionAnimationBehaviour](Assets/UnityScreenNavigator/Runtime/Core/Shared/SimpleTransitionAnimationBehaviour.cs) for the practical implementation.

Then, attach this component and set the `Asset Type` to `Mono Behaviour` and assign the reference to `Animation Behaviour`.

#### Change transition animation according to partner screen
For example, when screen A enters and screen B exits, screen B is called the "Partner Screen" of screen A.

If you enter the name of the partner screen in the property shown below, the transition animation will be applied only when this name matches the partner screen name.

<p align="center">
  <img width="60%" src="https://user-images.githubusercontent.com/47441314/137632918-9d777817-d2dc-43c9-bd7e-c6a1713a5f26.png">
</p>

By default, the prefab name is used as the screen name for pages and modals.  
If you want to name it explicitly, uncheck `Use Prefab Name As Identifier` and enter a name in the `Identifier` property. For a sheet, set `Identifier` directly.

<p align="center">
  <img width="60%" src="https://user-images.githubusercontent.com/47441314/137632986-f5727a42-4c27-48aa-930d-e7b0673b978f.png">
</p>

In addition, regular expressions can be used for the `Partner Page Identifier Regex`, `Partner Modal Identifier Regex`, and `Partner Sheet Identifier Regex` fields.  
And if multiple animations are set, they will be evaluated in order from top.

#### Screen transition animation and drawing order
In the transition animation of a screen with a partner screen, the drawing order can be important.  
For example, an animation where the screen covers the partner screen.

If you want to control the drawing order, use the `Rendering Order` property.

<p align="center">
  <img width="60%" src="https://user-images.githubusercontent.com/47441314/137633021-4e864c77-baa0-4d42-a8e7-b0183f7302f5.png">
</p>

During screen transitions, screens with higher rendering order values are drawn in front.

Note that modals do not have a `Rendering Order` property, since the newest one is always displayed in front.

#### Create simple transition animations easily
You can use `SimpleTransitionAnimationObject` as a simple transition animation implementation.

This can be created from `Assets > Create > Screen Navigator > Simple Transition Animation`.  
Then, a ScriptableObject as shown below will be generated, and you can set up the animation from the Inspector.

<p align="center">
  <img width="60%" src="https://user-images.githubusercontent.com/47441314/137326944-112e0254-cd27-4d49-a32b-9c436b9537e4.png">
</p>

You can also use `SimpleTransitionAnimationBehaviour` as a MonoBehaviour implementation of this.  
This is used by attaching it directly to a GameObject.

<p align="center">
  <img width="60%" src="https://user-images.githubusercontent.com/47441314/137326555-90cdce8d-98da-4a00-99cc-5a65c1086760.png">
</p>

Description of each property is as follows.

|Property Name|Description|
|-|-|
|Delay|Delay time before the animation starts (seconds).|
|Duration|Animation duration (seconds).|
|Ease Type|Type of the easing functions.|
|Before Alignment|Relative position from the container before transition.|
|Before Scale|Scale before transition.|
|Before Alpha|Transparency before transition.|
|After Alignment|Relative position from the container after transition.|
|After Scale|Scale after transition.|
|After Alpha|Transparency after transition.|

#### Implement interactive animation with partner screen
You can also create animations that refer to the state of the partner screen.  
In the following example, the image of the previous modal is enlarged while seamlessly transitioning to the next modal.

<p align="center">
  <img width="60%" src="https://user-images.githubusercontent.com/47441314/137315378-974395a8-f910-41a9-8e07-2964efded848.gif">
</p>

To implement this, first create a class that derived from `TransitionAnimationObject` or `TransitionAnimationBehaviour`.  
Then, refer to the `PartnerRectTransform` property to get the partner screen.  
If the partner screen does not exist, `PartnerRectTransform` will be null.

Please refer to [UnitPortraitModalTransitionAnimation](Assets/Demo/Core/Scripts/View/UnitPortraitViewer/UnitPortraitModalTransitionAnimation.cs) in demo for the practical implementation.

#### Create animation with Timeline
You can use Timeline to create transition animation.  
It is recommended to use Timeline for complex transition animation.

<p align="center">
  <img width="60%" src="https://user-images.githubusercontent.com/47441314/137634258-135b454e-04b5-49e8-a87a-bfb6ede03f49.gif">
</p>

To implement this, first attach the `Timeline Transition Animation Behaviour` to a GameObject.  
And assign `Playable Director` and `Timeline Asset` to properties.

<p align="center">
  <img width="60%" src="https://user-images.githubusercontent.com/47441314/137633599-dd8b204e-e6ec-46bf-b93c-ee54b4ac3d59.png">
</p>

`Play On Awake` property of `Playable Director` need to be unchecked.

<p align="center">
  <img width="60%" src="https://user-images.githubusercontent.com/47441314/137633492-4d837177-a381-486f-8942-df26e522da91.png">
</p>

Finally, assign this `Timeline Transition Animation Behaviour` to the `Animation Container`.

<p align="center">
  <img width="60%" src="https://user-images.githubusercontent.com/47441314/137633821-1fa1a8d6-ca41-49ca-aacf-dcf7f744c0b1.png">
</p>

In addition, I recommend [UnityUIPlayables](https://github.com/Haruma-K/UnityUIPlayables) to create uGUI animations with Timeline.

<p align="center">
  <img width="60%" src="https://user-images.githubusercontent.com/47441314/113313016-cf9afe80-9345-11eb-9aa9-422c53b5a3f8.gif">
</p>

## Lifecycle Events
Events tied to a screen's lifecycle run during screen transitions.  
You can hook into these events to run code when a screen is initialized or before or after a transition.

`Initialize`, `Will...`, and `Cleanup` return `Awaitable`. The `Did...` methods return `void`.

#### Lifecycle events of the page
By overriding following methods in the class derived from the `Page` class,  
you can write the processes associated with the lifecycle of the page.

```cs
using UnityEngine;
using UnityScreenNavigator;

public class SomePage : Page
{
    // Called just after this page is loaded.
    public override async Awaitable Initialize() { await base.Initialize(); }
    // Called just before this page is released.
    public override async Awaitable Cleanup() { await base.Cleanup(); }
    // Called just before this page is displayed by the Push transition.
    public override async Awaitable WillPushEnter() { await base.WillPushEnter(); }
    // Called just after this page is displayed by the Push transition.
    public override void DidPushEnter() { }
    // Called just before this page is hidden by the Push transition.
    public override async Awaitable WillPushExit() { await base.WillPushExit(); }
    // Called just after this page is hidden by the Push transition.
    public override void DidPushExit() { }
    // Called just before this page is displayed by the Pop transition.
    public override async Awaitable WillPopEnter() { await base.WillPopEnter(); }
    // Called just after this page is displayed by the Pop transition.
    public override void DidPopEnter() { }
    // Called just before this page is hidden by the Pop transition.
    public override async Awaitable WillPopExit() { await base.WillPopExit(); }
    // Called just after this page is hidden by the Pop transition.
    public override void DidPopExit() { }
}
```

You can also register lifecycle events externally by `Page.AddLifecycleEvent()` as below.

```cs
// IPageLifecycleEvent is the interface that has lifecycle events described above.
// You can specify the execution priority with the second argument.
//  Less than 0: executed before Page lifecycle event.
//  Greater than 0: executed after Page lifecycle event.
IPageLifecycleEvent lifecycleEventImpl;
Page page;
page.AddLifecycleEvent(lifecycleEventImpl, -1);

// It is also possible to register only some lifecycle events as follows.
async Awaitable OnWillPushEnter()
{
    // Some code.
    await Awaitable.WaitForSecondsAsync(0.1f);
}
page.AddLifecycleEvent(onWillPushEnter: OnWillPushEnter);
```

And you can also hook transition events from the container by passing object that implements `IPageContainerCallbackReceiver` to `PageContainer.AddCallbackReceiver()`.

```cs
public interface IPageContainerCallbackReceiver
{
    // Called just before the Push transition is executed.
    void BeforePush(Page enterPage, Page exitPage);
    // Called just after the Push transition is executed.
    void AfterPush(Page enterPage, Page exitPage);
    // Called just before the Pop transition is executed.
    void BeforePop(Page enterPage, Page exitPage);
    // Called just after the Pop transition is executed.
    void AfterPop(Page enterPage, Page exitPage);
}
```

Note that if you implement `IPageContainerCallbackReceiver` to `MonoBehaviour` and attach it to GameObject of the container,  
it will be registered to `PageContainer` without calling `PageContainer.AddCallbackReceiver()`.

#### Lifecycle events of the modal
By overriding following methods in the class derived from the `Modal` class,  
you can write the processes associated with the lifecycle of the modal.

```cs
using UnityEngine;
using UnityScreenNavigator;

public class SomeModal : Modal
{
    // Called just after this modal is loaded.
    public override async Awaitable Initialize() { await base.Initialize(); }
    // Called just before this modal is released.
    public override async Awaitable Cleanup() { await base.Cleanup(); }
    // Called just before this modal is displayed by the Push transition.
    public override async Awaitable WillPushEnter() { await base.WillPushEnter(); }
    // Called just after this modal is displayed by the Push transition.
    public override void DidPushEnter() { }
    // Called just before another modal is pushed over this modal.
    public override async Awaitable WillPushExit() { await base.WillPushExit(); }
    // Called just after another modal is pushed over this modal.
    public override void DidPushExit() { }
    // Called just before this modal is displayed by the Pop transition.
    public override async Awaitable WillPopEnter() { await base.WillPopEnter(); }
    // Called just after this modal is displayed by the Pop transition.
    public override void DidPopEnter() { }
    // Called just before this modal is hidden by the Pop transition.
    public override async Awaitable WillPopExit() { await base.WillPopExit(); }
    // Called just after this modal is hidden by the Pop transition.
    public override void DidPopExit() { }
}
```

You can also register lifecycle events externally by `Modal.AddLifecycleEvent()` as below.

```cs
// IModalLifecycleEvent is the interface that has lifecycle events described above.
// You can specify the execution priority with the second argument.
//  Less than 0: executed before Modal lifecycle event.
//  Greater than 0: executed after Modal lifecycle event.
IModalLifecycleEvent lifecycleEventImpl;
Modal modal;
modal.AddLifecycleEvent(lifecycleEventImpl, -1);

// It is also possible to register only some lifecycle events as follows.
async Awaitable OnWillPushEnter()
{
    // Some code.
    await Awaitable.WaitForSecondsAsync(0.1f);
}
modal.AddLifecycleEvent(onWillPushEnter: OnWillPushEnter);
```

And you can also hook transition events from the container by passing object that implements `IModalContainerCallbackReceiver` to `ModalContainer.AddCallbackReceiver()`.

```cs
public interface IModalContainerCallbackReceiver
{
    // Called just before the Push transition is executed.
    void BeforePush(Modal enterModal, Modal exitModal);
    // Called just after the Push transition is executed.
    void AfterPush(Modal enterModal, Modal exitModal);
    // Called just before the Pop transition is executed.
    void BeforePop(Modal enterModal, Modal exitModal);
    // Called just after the Pop transition is executed.
    void AfterPop(Modal enterModal, Modal exitModal);
}
```

Note that if you implement `IModalContainerCallbackReceiver` to `MonoBehaviour` and attach it to GameObject of the container,  
it will be registered to `ModalContainer` without calling `ModalContainer.AddCallbackReceiver()`.

#### Lifecycle events of the sheet
By overriding following methods in the class derived from the `Sheet` class,  
you can write the processes associated with the lifecycle of the sheet.

```cs
using UnityEngine;
using UnityScreenNavigator;

public class SomeSheet : Sheet
{
    // Called just after this sheet is loaded.
    public override async Awaitable Initialize() { await base.Initialize(); }
    // Called just before this sheet is released.
    public override async Awaitable Cleanup() { await base.Cleanup(); }
    // Called just before this sheet is displayed.
    public override async Awaitable WillEnter() { await base.WillEnter(); }
    // Called just after this sheet is displayed.
    public override void DidEnter() { }
    // Called just before this sheet is hidden.
    public override async Awaitable WillExit() { await base.WillExit(); }
    // Called just after this sheet is hidden.
    public override void DidExit() { }
}
```

You can also register lifecycle events externally by `Sheet.AddLifecycleEvent()` as below.

```cs
// ISheetLifecycleEvent is the interface that has lifecycle events described above.
// You can specify the execution priority with the second argument.
//  Less than 0: executed before Sheet lifecycle event.
//  Greater than 0: executed after Sheet lifecycle event.
ISheetLifecycleEvent lifecycleEventImpl;
Sheet sheet;
sheet.AddLifecycleEvent(lifecycleEventImpl, -1);

// It is also possible to register only some lifecycle events as follows.
async Awaitable OnWillEnter()
{
    // Some code.
    await Awaitable.WaitForSecondsAsync(0.1f);
}
sheet.AddLifecycleEvent(onWillEnter: OnWillEnter);
```

And you can also hook transition events from the container by passing object that implements `ISheetContainerCallbackReceiver` to `SheetContainer.AddCallbackReceiver()`.

```cs
public interface ISheetContainerCallbackReceiver
{
    // Called just before the Show transition is executed.
    void BeforeShow(Sheet enterSheet, Sheet exitSheet);
    // Called just after the Show transition is executed.
    void AfterShow(Sheet enterSheet, Sheet exitSheet);
    // Called just before the Hide transition is executed.
    void BeforeHide(Sheet exitSheet);
    // Called just after the Hide transition is executed.
    void AfterHide(Sheet exitSheet);
}
```

Note that if you implement `ISheetContainerCallbackReceiver` to `MonoBehaviour` and attach it to GameObject of the container,  
it will be registered to `SheetContainer` without calling `SheetContainer.AddCallbackReceiver()`.

## Loading Screen Resources

#### Change the loading method of screen resources
As mentioned above, by default, the resources of each screen are placed in the Resources folder as Prefab.

If you want to change the loading method, first create a ScriptableObject derived from `AssetLoaderObject`.  
`AssetLoaderObject` is an implementation of `IAssetLoader`. Implement the following method, which the container calls on the main thread.

```cs
// Asynchronously load the resource indicated by the key.
Awaitable<AssetHandle<T>> LoadAsync<T>(string key, CancellationToken cancellationToken = default)
    where T : Object;
```

Here, `Object` is `UnityEngine.Object`. The declaration of `AssetHandle<T>` is `sealed class AssetHandle<T> : IDisposable where T : Object`. Its read-only `Asset` property holds the loaded asset, and `Dispose()` runs the release action at most once.

The loader owns the resources until the load succeeds and releases them if it fails or is canceled. Each successful call returns a new handle that can be disposed independently. The caller disposes the handle when it no longer needs the asset. The `cancellationToken` only cancels a load in progress. Handles already returned are unaffected.

v2 removes synchronous `Load<T>()`, the `loadAsync` argument, and `IAssetLoader.Release()`. The old `AssetLoadHandle<T>`, `IAssetLoadHandleSetter<T>`, `AssetLoadStatus`, and `PercentComplete` APIs were removed as well.

Please refer to [ResourcesAssetLoader](Assets/UnityScreenNavigator/Runtime/Foundation/AssetLoader/ResourcesAssetLoader.cs) for the practical implementation.  
After creating it, assign its instance to the `Asset Loader` field in `UnityScreenNavigatorSettings`.

<p align="center">
  <img width="60%" src="https://user-images.githubusercontent.com/47441314/137721037-18c84aad-28d3-4dd8-9a4a-4450a80badd2.png">
</p>

You can create `UnityScreenNavigatorSettings` from `Assets > Create > Screen Navigator Settings`.

You can also set the `IAssetLoader` for each container by setting the `AssetLoader` property of each `Container`.

#### Use Addressable Asset System for the loading
An implementation of `IAssetLoader` for the Addressable Asset System is provided by default.  
If you want to load each screen with an address, follow the steps below to set it up.

1. Install the Addressables package.
2. Select `Assets > Create > Resource Loader > Addressable Asset Loader`.
3. Assign the ScriptableObject created in step 2 to the `Asset Loader` field in `UnityScreenNavigatorSettings`.

#### Preloading
The pages and the modals are loaded only after a screen transition is requested.  
When loading a large resource, it may take a long time to load and prevent smooth transitions.

In such a case, it is useful to preload resources in advance.  
The following is an example of preloading with `PageContainer`.

```cs
const string pageName = "FooPage";
PageContainer container;

// Preload FooPage and wait for the end of the preloading.
await container.Preload(pageName);

// Transition smoothly because FooPage has been preloaded.
await container.Push(pageName, true);

// Release the preloaded FooPage.
container.ReleasePreloaded(pageName);
```

`ReleasePreloaded()` releases the preload handle for that resource key.

Check `IsPreloadRequested()` for a pending or completed preload, or `IsPreloaded()` for a completed one. Calling `ReleasePreloaded()` during loading causes `Preload()` to throw `OperationCanceledException` when awaited.

If there is no preload for the key, for example after a failed preload or after the container is destroyed, `ReleasePreloaded()` throws `InvalidOperationException` immediately.

Please refer to [TransitionService in demo](Assets/Demo/Core/Scripts/Composition/TransitionService.cs#L86) for the practical implementation.  
The demo preloads the Shop prefab before Home appears and releases it in Home's `onWillPopExit` callback when Home is popped.

## Error Handling

Always `await` the `Awaitable` returned by a transition, `Register()`, or `Preload()`. These operations call `Debug.LogException()` before propagating an exception, even if the caller skips `await`. Cancellation caused by container destruction is excluded from this logging.

Transition methods check their preconditions before taking the lock that prevents simultaneous transitions in the same container. Registration also validates its arguments before loading.

| Exception | Examples |
| --- | --- |
| `InvalidOperationException` | A transition is already running in the same container, the sheet to show is already active, or there is no active sheet to hide. |
| `ArgumentNullException` | The resource key passed to `Push()` or `Register()` is null, or the sheet ID or resource key passed to a show method is null. |
| `ArgumentException` | The ID passed to `Push()` or `Register()` is already in use, including IDs reserved by a pending sheet registration. |
| `KeyNotFoundException` | The sheet ID or resource key passed to a show method is unknown. |
| `ArgumentOutOfRangeException` | `popCount` is outside the range from 1 to the number of screens, or the destination is the current screen. |

If a destination ID is missing from the history, the destination ID overload of `Pop()` throws `Exception` directly, before it returns an `Awaitable` or logs anything.

- **`Push()` and `Show()` (including `ShowByResourceKey()`)** roll back on failure before the transition is committed. This includes loading, `onLoad`, `Initialize`, and the `Before...` and `Will...` callbacks that apply to the operation. A failed `Push()` discards the new screen. A failed `Show()` leaves the sheet registered. Once committed, the transition reaches its final state even if an animation or a `Did...` or `After...` callback fails. In both cases, the container releases the lock before passing the exception to the caller.
- **`Register()`** runs without taking the transition lock. On failure it rolls back the registration, schedules destruction and asset release, and propagates the exception. If `Initialize` has started, the container runs `Cleanup` in the background. If `onLoad` fails, the container skips `Cleanup`.
- **`Pop()` and `Hide()`** reach their final state even if a step fails after the transition starts. They release the lock before passing the exception to the caller. A hidden sheet stays registered.

If the container is destroyed during a transition, awaiting it throws `OperationCanceledException` without logging it. Any failures collected before cancellation are available through `InnerException`.

Container destruction also cancels pending registrations and preloads. `UnregisterAll()` cancels pending registrations too.

When `Push()` rolls back, it follows the same `Cleanup` rules as `Register()`. Write `Cleanup` so it can run even when initialization is incomplete.

After `Pop()` or rollback, the container destroys the screen and releases its asset once `Cleanup` finishes. The transition or registration can finish while cleanup is still running. On container destruction or `UnregisterAll()`, the container proceeds with destruction and release without waiting for `Cleanup`. Turn off `Call Cleanup When Destroy` in the settings to skip calling it in those paths.

When a screen is being destroyed, the container logs exceptions from `Cleanup` or asset release and continues destroying screens and releasing assets. The library suppresses cancellation from `Cleanup` during container destruction and from `Cleanup` started by `UnregisterAll()`.

When a preload fails to load its asset, it releases its resources automatically, so you can retry with the same key. Destroying the container releases any remaining preloads.

If asset release fails when you call `ReleasePreloaded()` on a completed preload, `ReleasePreloaded()` throws the exception directly to the caller and leaves logging to the caller.

Exception collection preserves a single failure and groups multiple failures in an `AggregateException`. It drops direct `OperationCanceledException` instances when other failures are present, and propagates the first cancellation if all were cancellations. Transitions then flatten aggregate exceptions so their causes are available in `InnerExceptions`.

## Other Features

#### Pop multiple screens at once
In `PageContainer` and `ModalContainer`, you can pop multiple screens at once.
To do this, specify the number of screens to be popped in the second argument of `PageContainer.Pop()` or `ModalContainer.Pop()`.

```cs
PageContainer pageContainer;
await pageContainer.Pop(true, 2);

ModalContainer modalContainer;
await modalContainer.Pop(true, 2);
```

You can also specify the destination `PageID` or `ModalID`.
`PageID` and `ModalID` can be obtained using the `onLoad` callback of `Push()` as shown below.


```cs
PageContainer pageContainer;
await pageContainer.Push("fooPage", true, onLoad: x =>
{
    var pageId = x.pageId;
});

ModalContainer modalContainer;
await modalContainer.Push("fooModal", true, onLoad: x =>
{
    var modalId = x.modalId;
});
```

In addition, you can specify any ID by specifying the `pageId` or `modalId` argument of `Push()`.

```cs
PageContainer pageContainer;
await pageContainer.Push("fooPage", true, pageId: "MyPageID");

ModalContainer modalContainer;
await modalContainer.Push("fooModal", true, modalId: "MyModalID");
```

Every popped page or modal receives `WillPopExit`, `DidPopExit`, and `Cleanup`, including screens between the active screen and the destination.
In `PageContainer`, the transition animation of the skipping pages will not be played.
In `ModalContainer`, the transition animation when the skipped modals are closed will be played simultaneously.

#### Don't stack pages in history
There are some pages that you want to skip on transition back, such as loading screen.

In such a case, you can prevent the page from being stacked in the history by setting the optional argument `stack` to `false` in the `PageContainer.Push()`.   
The instance of this page is removed from the history when transitioning to the next page and destroyed after `Cleanup` finishes, so it is skipped when going back.

```cs
PageContainer container;

// Transition to FooPage without stacking it in the history.
await container.Push("FooPage", true, stack: false);

// Transition to BarPage, and FooPage is disposed after Cleanup finishes.
await container.Push("BarPage", true);

// When Pop, it does not back to FooPage, but to the page before it.
await container.Pop(true);
```

Please refer to [TransitionService in demo](Assets/Demo/Core/Scripts/Composition/TransitionService.cs#L74) for the practical implementation.  
Transition to the loading page without stacking.

#### Change the backdrop of modals
In default, a black semi-transparent screen is set as the modal backdrop.  
You can change this in the settings.

To do this, first attach the `Modal Backdrop` component to the modal backdrop view, and make it a prefab.

Next, assign this prefab as the modal backdrop.  
To change the modal backdrop of the whole application, assign it to `Modal Backdrop Prefab` in `UnityScreenNavigatorSettings`.

<p align="center">
  <img width="60%" src="https://user-images.githubusercontent.com/47441314/137837643-f5c7cc13-a379-4c0f-9c34-1e9c19869136.png">
</p>

You can create `UnityScreenNavigatorSettings` from `Assets > Create > Screen Navigator Settings`.

You can also set the backdrop for each `Modal Container` by assigning the prefab to the `Override Backdrop Prefab` of the `Modal Container`.

#### Close the active modal when the backdrop is clicked
In default, the backdrop is not clickable.  
If you want to close the active modal when the backdrop is clicked, first change the backdrop by the steps above.  
Then, check the **Close Modal When Clicked** option of the **Modal Backdrop** component.

<p align="center">
  <img width=500 src="https://user-images.githubusercontent.com/47441314/182382933-14af7d19-50e4-4cbc-ac89-bd9702df26af.png">
</p>

#### Enable interaction during transitions
From the start of transition to the end, interactions of all containers such as clicking on the screen are disabled.

You can change the settings by changing `Enable Interaction In Transition` and `Control Interactions Of All Containers` property of `UnityScreenNavigatorSettings`.
In default, `Enable Interaction In Transition` is `false` and `Control Interactions Of All Containers` is `true`.

To enable interaction during transitions, set `Enable Interaction In Transition` to `true`.
And if you want to disable interaction only for the container that is currently transitioning, keep `Enable Interaction In Transition` to `false` and set `Control Interactions Of All Containers` to `false`.

<p align="center">
  <img width="60%" src="https://user-images.githubusercontent.com/47441314/200176139-4de8c94e-60f4-4db9-8abf-7b6d50bea09e.png">
</p>

You can create `UnityScreenNavigatorSettings` from `Assets > Create > Screen Navigator Settings`.

However, it is not possible to transition to other screen while transitioning in one container.  
So you need to control the transition timing appropriately if you enable interaction.

#### Disable masking for container
By default, the part of the screen under the container that is outside the container is masked.  
If you want to show the screen outside the container, uncheck the `Rect Mask 2D` component attached to the container's GameObject.

<p align="center">
  <img width="60%" src="https://user-images.githubusercontent.com/47441314/137837996-42eacaae-8852-40f4-acfd-41f8bf9110a3.png">
</p>

#### Get information about playing animation information
You can get the information about the transition animation currently playing from the following members of the `Page`, `Modal`, and `Sheet` classes.

| Member | Description |
|-|-|
| IsTransitioning | Whether in transition or not. |
| TransitionAnimationType | Type of the transition animation. If not in transition, return null. |
| TransitionAnimationProgress | Progress of the transition animation. |
| TransitionAnimationProgressChanged | Event when the progress of the transition animation changes. |

#### Use loaded Prefab instances when loading screens
The `PreloadedAssetLoaderObject` allows you to instantiate screens from preloaded Prefabs without loading them through Resources or Addressables.
Register the key and Prefab in the ScriptableObject created from `Assets > Create > Resource Loader > Preloaded Asset Loader` as shown below. Then assign the ScriptableObject to the `Asset Loader` field in `UnityScreenNavigatorSettings`.

<p align="center">
  <img width="60%" src="https://user-images.githubusercontent.com/47441314/174422762-5942a833-3a89-43bb-ab5f-a59eecaff1f6.png">
</p>

I also provide `PreloadedAssetLoader` implementation for runtime.

#### Changing the Behavior of the Modal Backdrop
You can change the behavior of the modal backdrop as follows by changing the Backdrop Strategy from the `ModalContainer` Inspector.

| Setting Value                 | Description                                                         |
|-------------------------------|---------------------------------------------------------------------|
| Generate Per Modal            | Generate a backdrop for each modal                                |
| Only First Backdrop           | Generate a backdrop only for the first modal, and do not add a backdrop for the second and subsequent ones |
| Change Order Before Animation | Change the rendering order of the first generated backdrop and reuse it when generating the second modal (change the rendering order before the animation) |
| Change Order After Animation  | Change the rendering order of the first generated backdrop and reuse it when generating the second modal (change the rendering order after the animation) |

## FAQ

#### How to make each Screen with Scene instead of Prefab
You can load the Screen placed in the Scene by implementing `IAssetLoader`.
Implement `LoadAsync()` to load the Scene file that contains the requested screen and return its GameObject in an `AssetHandle<GameObject>`. The container instantiates a copy of the object in the handle.
See [Change the loading method of screen resources](#change-the-loading-method-of-screen-resources) for details.

#### How to separate view and logic
I wrote the blog post below to demonstrate the concept and implementation.

https://light11.hatenadiary.com/entry/2022/01/11/193925
(Sorry but Japanese only)

#### How to pass data to each screen
First, as an example, data is passed to the screen when loading is completed in the demo scene. [TransitionService](Assets/Demo/Core/Scripts/Composition/TransitionService.cs#L134) uses the `onLoad` callback to set up a presenter with the loaded modal and the selected unit ID before `Initialize` runs.

However, there are many other possible ways to pass data.
For example, there may be a case where you want to use a DI Container to set data.
Therefore, it is the policy of this library not to implement and enforce a specific way.

#### How to reuse popped pages or modals
Popped pages and modals are destroyed after `Cleanup` finishes and cannot be reused.

The essence of the desire for reuse can be categorized into the following two types.

1. not wanting to load screen resources each time
2. want to preserve the state of the screen

Of these, the load time issue can be resolved by [Preloading](#preloading).
As for state preserving, from the standpoint of maintainability, state and view should be decoupled so that they can be reconstructed.

In addition, in general, from usability standpoint, it is "Tab" transition that should retain state.
In this library as well, the state is always preserved in transitions using "Sheet" to implement tabs.
See [Create sheet and transition](#create-sheet-and-transition) for details.

And if reusable, users will need to manage the lifecycle by themselves. 
In other words, when it is no longer needed, users must call the Cleanup method to destroy instance and clean up the memory.

## License
This software is released under the MIT License.  
You are free to use it within the scope of the license.  
However, the following copyright and license notices are required for use.

* https://github.com/Haruma-K/UnityScreenNavigator/blob/master/LICENSE.md
