# Tooark.Notifications

Library for creating and managing notifications and alerts, easing communication and monitoring in .NET projects.

📖 **Docs:** [Tooark.Notifications on the site](https://tooark.com/nuget-tooark/packages/tooark.notifications.html) · [All packages](https://tooark.com/nuget-tooark/) · [API reference](https://tooark.com/nuget-tooark/api/index.html)

🌍 **Languages:** 🇺🇸 **English (this file)** · [🇧🇷 Português](https://github.com/Tooark/nuget-tooark/blob/main/Tooark.Notifications/README.pt-BR.md)

---

## 📑 Contents

- [Installation](#-installation)
- [Classes](#-classes)
  - [NotificationItem](#1-notification-item)
  - [Notification](#2-notification)
  - [NotificationList](#3-notification-list)
  - [NotificationErrorMessages](#4-error-messages)
- [Usage Examples](#-usage-examples)
- [Contributing](#-contributing)
- [Help & Security](#-help--security)
- [Support](#-support)
- [License](#-license)

---

## 🔧 Installation

```bash
dotnet add package Tooark.Notifications
```

The package has no configuration. `Notification` is used through inheritance, in classes that accumulate
the result of several checks — such as the Tooark value objects and entities —, and the mutators are
protected: the object itself accumulates the notification, not whoever consumes it. For items that already
exist, coming from outside the object, there is `NotificationList` (since v4.11.0), created directly from them.

Messages are stored as a **key**, not as final text. Translation is done by the layer that builds the
response, such as the `ResponseDto` of [`Tooark.Dtos`](https://www.nuget.org/packages/Tooark.Dtos).

---

## 🧱 Classes

The available classes are:

### 1. Notification Item

**Purpose:**
Represents the structure of a notification item with message, key and error code. The values are normalized on construction and the instance is read-only.

**Properties:**

- `Message`: The notification message.
- `Key`: The notification key.
- `Code`: The notification error code.

**Methods:**

- `NotificationItem(string? message)`: Creates a new instance with the `Unknown` key and the `T.ERR` code.
- `NotificationItem(string? message, string? key)`: Creates a new instance with the given key and the `T.ERR` code.
- `NotificationItem(string? message, string? key, string? code)`: Creates a new instance with the given key and code.

The three parameters accept a missing value because the constructor already handled it: a blank message
becomes `Notifications.MessageNullEmpty`, a blank key becomes `Unknown` and a blank code becomes `T.ERR`.
The signature declared non-nullable while the body checked for null — whoever passed a `string?` got a
compiler warning for a path that always worked.

- `ToString()`: Returns the notification message.
- `string`: Implicitly converts a `NotificationItem` instance to a string, returning the message. A null instance returns an empty string.
- `NotificationItem`: Implicitly converts a string to a `NotificationItem` instance, with the `Unknown` key and the `T.ERR` code.

**Value normalization:**

| Parameter | Null, empty or blank             | Other values                                           |
| --------- | -------------------------------- | ------------------------------------------------------ |
| `message` | `Notifications.MessageNullEmpty` | Leading and trailing whitespace removed                |
| `key`     | `Unknown`                        | All whitespace removed, including tabs and line breaks |
| `code`    | `T.ERR`                          | Leading and trailing whitespace removed                |

[**Usage Example**](#notification-item)

### 2. Notification

**Purpose:**
Abstract class that manages the notification list of the object inheriting it. It is the base of `ValueObject`, `BaseEntity` and `Validation`.

Creating and clearing notifications is protected: only the object itself decides what it notifies. Aggregating existing notifications is public, allowing the validation result of other objects to be composed.

**Properties:**

- `Notifications`: Returns the read-only list of notifications.
- `IsValid`: Returns true if the notification list is empty.
- `Count`: Returns the number of notifications.
- `Codes`: Returns the list of error codes of the notifications.
- `Keys`: Returns the list of keys of the notifications.
- `Messages`: Returns the list of messages of the notifications.

**Public methods:**

- `AddNotifications(Notification notification)`: Adds the notifications of another notification to the notification list.
- `AddNotifications(params Notification[] notifications)`: Adds the notifications of a collection of notifications to the notification list.

**Protected methods:**

- `AddNotification(NotificationItem notification)`: Adds a notification item to the notification list.
- `AddNotification(Type property, string message)`: Adds a notification item using the type name as key.
- `AddNotification(Type property, string message, string code)`: Adds a notification item using the type name as key, with an error code.
- `AddNotification(string message, string key)`: Adds a notification item with message and key.
- `AddNotification(string message, string key, string code)`: Adds a notification item with message, key and error code.
- `AddNotifications(ICollection<NotificationItem> notifications)`: Adds a collection of notification items to the notification list.
- `AddNotifications(IEnumerable<NotificationItem> notifications)`: Adds a sequence of notification items to the
  notification list. It accepts the `IReadOnlyCollection<NotificationItem>` that `Notifications` and
  `GetNotifications()` return. The sequence is read in full before anything is added, so a query over the list
  itself (`Notifications.Where(...)`) works; passing `Notifications` itself has no effect.
- `ClearNotifications()`: Clears the notification list. It replaces the `Clear()` of the 4.x line, **removed in
  v5.0.0** (obsolete since v4.8.0): the name collided with domain methods of the entities, and a `Clear()` of your
  own hid the base one (`CS0108`). The name is now free for your entities.

**Null handling:**

| Situation                                                                            | Behavior                                               |
| ------------------------------------------------------------------------------------ | ------------------------------------------------------ |
| Null `NotificationItem` in `AddNotification`, or null argument in `AddNotifications` | Adds the `Notifications.NotificationNull` notification |
| Null item inside a collection                                                        | Ignored, without changing the list                     |
| Adding the instance itself in `AddNotifications`                                     | No effect, the list is not changed                     |
| Adding its own `Notifications` in `AddNotifications(IEnumerable<NotificationItem>)`  | No effect, the list is not changed                     |

[**Usage Example**](#notification)

### 3. Notification List

**Purpose:**
Sealed class `NotificationList`, available since v4.11.0: a concrete notification, created from items that already exist. It inherits from `Notification`, so it has the same properties and is accepted wherever a `Notification` is expected.

`Notification` only takes items through protected methods, because the object itself is the one that notifies. `NotificationList` covers the case where the items come from outside the object and need to travel as a notification: the field errors of a validation, the errors returned by another service, a list built by the application.

The exceptions of [`Tooark.Exceptions`](https://www.nuget.org/packages/Tooark.Exceptions) accept a `Notification` and preserve the key and the code of each item, so `new BadRequestException(new NotificationList(items))` carries the whole list to the response.

**Methods:**

- `NotificationList(IEnumerable<NotificationItem> notifications)`: Creates the notification with the given items, in the order they came, keeping the message, the key and the code of each one. The sequence is enumerated only once.

Items go in through the constructor only: there is no public method to add an item afterwards. Public aggregation (`AddNotifications`) remains available, as in any `Notification`.

**Null handling:**

| Situation                       | Behavior                                   |
| ------------------------------- | ------------------------------------------ |
| Null collection                 | Throws `ArgumentNullException`             |
| Null item inside the collection | Ignored, without changing the list         |
| Empty collection                | Notification without items, `IsValid` true |

[**Usage Example**](#notification-list)

### 4. Error Messages

**Purpose:**
Static class `NotificationErrorMessages` with the messages generated by the library itself. They are translation keys, not final texts.

| Constant               | Value                            | When it occurs                                          |
| ---------------------- | -------------------------------- | ------------------------------------------------------- |
| `MessageIsNullOrEmpty` | `Notifications.MessageNullEmpty` | Null, empty or whitespace-only message                  |
| `NotificationIsNull`   | `Notifications.NotificationNull` | Notification or collection received as argument is null |

---

## 📝 Usage Examples

### Notification Item

```csharp
// Message, with the 'Unknown' key and the 'T.ERR' code
var notification1 = new NotificationItem("Example message");

// Message and key, with the 'T.ERR' code
var notification2 = new NotificationItem("Example message", "ExampleKey");

// Message, key and code
var notification3 = new NotificationItem("Example message", "ExampleKey", "XPTO1");

// The key has its whitespace removed
var notification4 = new NotificationItem("Example message", "Example Key");
var key = notification4.Key; // "ExampleKey"
```

### Notification

```csharp
// Adding notifications is protected: only the object itself notifies its errors
public class MyNotification : Notification
{
  public void NotifyError(string message)
  {
    AddNotification(message, "Error", "XPTO1");
  }
}

var myNotification = new MyNotification();

myNotification.NotifyError("An error occurred.");

var isValid = myNotification.IsValid; // False
var count = myNotification.Count; // 1
var codes = myNotification.Codes; // ["XPTO1"]
var keys = myNotification.Keys; // ["Error"]
var messages = myNotification.Messages; // ["An error occurred."]
var notifications = myNotification.Notifications; // [NotificationItem { Message = "An error occurred.", Key = "Error", Code = "XPTO1" }]
```

```csharp
// Aggregation is public: existing notifications can be composed from outside the object
public class MyValidation : Notification
{ }

var validation = new MyValidation();

validation.AddNotifications(myNotification, myOtherNotification);
```

### Notification List

```csharp
// Items that already exist, coming from outside the object: field errors of a validation, errors from another service
NotificationItem[] items =
[
  new("Email is required.", "Email", "XPTO1"),
  new("Name is too short.", "Name", "XPTO2")
];

var list = new NotificationList(items);

var isValid = list.IsValid; // False
var count = list.Count; // 2
var codes = list.Codes; // ["XPTO1", "XPTO2"]
var keys = list.Keys; // ["Email", "Name"]
var messages = list.Messages; // ["Email is required.", "Name is too short."]

// An empty list is a valid notification, without items
var empty = new NotificationList([]);
var emptyIsValid = empty.IsValid; // True
```

```csharp
// The list is a Notification: another notification aggregates it, and a Tooark.Exceptions exception takes it
validation.AddNotifications(list);

throw new BadRequestException(list);
```

---

## 🤝 Contributing

Contributions are welcome! Start with
[CONTRIBUTING.md](https://github.com/Tooark/nuget-tooark/blob/main/CONTRIBUTING.md) — it covers the development
workflow, the coding and commit conventions and the pull request checklist. Bugs and feature requests go through
the [issue templates](https://github.com/Tooark/nuget-tooark/issues/new/choose) of the
[Tooark](https://github.com/Tooark/nuget-tooark) repository.

By participating you agree to the
[Code of Conduct](https://github.com/Tooark/nuget-tooark/blob/main/CODE_OF_CONDUCT.md).

---

## 🆘 Help & Security

- ❓ **Questions, bugs, feature ideas** — see
  [SUPPORT.md](https://github.com/Tooark/nuget-tooark/blob/main/SUPPORT.md) for the right channel
- 🔒 **Security vulnerabilities** — do **not** open a public issue; follow
  [SECURITY.md](https://github.com/Tooark/nuget-tooark/blob/main/SECURITY.md)

---

## 💖 Support

If Tooark helps your projects, consider supporting its development:

- 💙 [GitHub Sponsors](https://github.com/sponsors/paulosfjunior)
- ☕ [Ko-fi](https://ko-fi.com/paulosfjunior)

Every contribution helps keep the project maintained and improving. Thank you! 🙏

---

## 📄 License

This project is licensed under the [BSD 3-Clause License](https://github.com/Tooark/nuget-tooark/blob/main/LICENSE).
