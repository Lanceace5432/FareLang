# Admin login screen

Copy `Login.cshtml` to `Areas/Admin/Views/Account/Login.cshtml` in your active ASP.NET Core MVC project. Copy `admin-login.css` to `wwwroot/css/admin-login.css`. Copy the `images` folder to `wwwroot/images/admin-login`.

The page uses `Layout = null` to avoid the scaffold's Bootstrap navigation, container, and footer changing this design. Its fonts load from Google Fonts.

The URLs assume `/`, `/FareMatrix`, `/Admin/Account/Login`, and `/Admin/Account/Request`. Adjust these four URLs if your controllers use different routes. The form posts `Email` and `Password` plus an anti-forgery token. Your AccountController needs an Admin area GET Login action returning this view and a POST Login action that validates the token and authenticates an authorized administrator. Display login failures using `ModelState.AddModelError(string.Empty, "...")` and return the view. This package contains presentation code only and does not create accounts or authenticate users.

The desktop layout follows Figma node 49:180 at 1440 by 1024. The narrow-screen rules are an implementation adaptation because no mobile frame was supplied. Existing landing and map pages are untouched.
